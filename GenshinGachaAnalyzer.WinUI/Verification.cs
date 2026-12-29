using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    static int verifyStarted;

    void VerifyThemeContrast()
    {
        static double Luminance(string hex)
        {
            static double Linear(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
            var c = ColorOf(hex);
            return .2126 * Linear(c.R / 255d) + .7152 * Linear(c.G / 255d) + .0722 * Linear(c.B / 255d);
        }
        void Check(string text, string background)
        {
            double a = Luminance(text), b = Luminance(background);
            if ((Math.Max(a, b) + .05) / (Math.Min(a, b) + .05) < 4.5)
                throw new InvalidOperationException($"{Skin.Key} dark={dark} contrast #{text} on #{background}");
        }
        Check(Primary, ButtonFill);
        Check(Primary, Blend(ButtonFill, ButtonShade, .12));
        Check(Primary, Blend(ButtonFill, ButtonShade, .23));
        foreach (var background in new[] { CanvasColor, Surface, Raised, Tint })
            foreach (var text in new[] { Ink, Sub, Accent })
                Check(text, background);
    }

    async void Verify(object sender, RoutedEventArgs args)
    {
        root.Loaded -= Verify;
        if (Interlocked.Exchange(ref verifyStarted, 1) != 0) return;
        try
        {
            if (!newProfile || guideStep != 0) throw new InvalidOperationException("first run");
            if (Environment.GetEnvironmentVariable("MARIONETTE_VERIFY_SWITCH") == "1")
            {
                // Simulate a transaction in progress during an in-place upgrade.
                Run(async () =>
                {
                    File.WriteAllText(Path.Combine(verify!, "busy.txt"), "ready");
                    for (int i = 0; i < 1200 && !switchRequested; i++) await Task.Delay(100);
                    if (!switchRequested) throw new InvalidOperationException("missing update handoff");
                    await Task.Delay(600);
                    File.WriteAllText(Path.Combine(verify!, "finished.txt"), "finished before exit");
                });
                return;
            }
            async Task ClickGuide(string label)
            {
                for (int attempt = 0; attempt < 150; attempt++)
                {
                    var button = Find<Button>(root).FirstOrDefault(b => b.IsLoaded && b.IsEnabled &&
                        (Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == label ||
                         b.Content as string == label));
                    if (button != null)
                    {
                        await ClickButton(button);
                        return;
                    }
                    await Task.Delay(20);
                }
                throw new InvalidOperationException($"Missing button '{label}', page {page}, guide {guideStep}.");
            }
            if (Environment.GetEnvironmentVariable("MARIONETTE_VERIFY_GUIDE") == "1")
            {
                await Capture("welcome", delay: 950);
                await ClickGuide("开始设置");
                await Capture("icons", delay: 850);
                await ClickGuide("显示异常");
                if (!compatibleIcons) throw new InvalidOperationException("icon fallback");
                await ClickGuide("使用兼容图标");
                await Capture("themes", delay: 950);
                await ClickGuide("芙芙");
                if (dark) await ClickGuide("切换到浅色");
                await Capture("furina");
                await ClickGuide("下一步");
                guideFolder = Path.Combine(verify!, "custom", "木偶祈愿档案");
                Draw();
                await Capture("privacy", delay: 950);
                await ClickGuide("下一步");
                await Capture("import-guide", delay: 950);
                await ClickGuide("先看演示档案");
                if (guideStep != -1 || settingsService.Load().StyleKey != "Furina" || location.IsNew ||
                    !settingsService.Load().CompatibleIcons || location.Resolve() != guideFolder || dark)
                    throw new InvalidOperationException("save onboarding");
                Navigate(8);
                await WaitForEntrance();
                await ClickGuide("重新体验首次引导");
                await ClickGuide("开始设置");
                await ClickGuide("恢复默认图标");
                await ClickGuide("显示正常");
                await ClickGuide("木偶");
                await ClickGuide("退出引导");
                if (guideStep != -1 || Skin.Key != "Furina" || !compatibleIcons || page != 8)
                    throw new InvalidOperationException("exit onboarding");
                File.WriteAllText(Path.Combine(verify!, "ok.txt"), "Verified welcome, icons, theme preview, privacy, demo and replay.");
                Close();
                return;
            }
            // A Loaded handler must return before replacing the window's visual tree.
            await Task.Delay(150);
            await ClickGuide("跳过引导");
            if (archive.Uid != null || archive.Pools[0].Pity != 34 || archive.Pools.Any(p => p.Total == 0)) throw new InvalidOperationException("demo");
            if (Title != "木偶祈愿分析") throw new InvalidOperationException("title");
            if (File.Exists(Path.Combine(archive.Folder, "preview.db"))) throw new InvalidOperationException("legacy preview database");
            if (!File.Exists(Path.Combine(archive.Folder, "gacha.db"))) throw new InvalidOperationException("shared database path");
            if (!File.Exists(Asset("10000149.png"))) throw new InvalidOperationException("official icon missing");
            if (Environment.GetEnvironmentVariable("MARIONETTE_VERIFY_CATALOG") == "1")
            {
                var fresh = await DownloadCatalog();
                ApplyCatalog(fresh);
                var cache = new Infrastructure.RuntimeArtworkCache(archive.Folder, true);
                var icon = Catalog.Resolve("10000149");
                var image = await cache.ResolveAsync("Items", icon.Id + ".png", icon.Icon);
                if (image == null || !File.Exists(image + ".source.json")) throw new InvalidOperationException("online avatar");
                var banner = Catalog.Events.Where(e => e.BannerFile != null && e.BannerUrl != null).MaxBy(e => e.From);
                if (banner == null || await cache.ResolveAsync("Banners", banner.BannerFile!, banner.BannerUrl, banner.BannerAlternate) == null)
                    throw new InvalidOperationException("online banner");
                File.WriteAllText(Path.Combine(verify!, "ok.txt"), $"Official images OK. {Catalog.Items.Count} items. {Catalog.CoverageText}");
                Close();
                return;
            }
            async Task Capture(string name, FrameworkElement? target = null, int delay = 550)
            {
                await Task.Delay(delay);
                var surface = target ?? (FrameworkElement)root.Children[0];
                var bmp = new RenderTargetBitmap();
                await bmp.RenderAsync(surface, (int)(surface.ActualWidth / root.XamlRoot.RasterizationScale), (int)(surface.ActualHeight / root.XamlRoot.RasterizationScale));
                var buffer = await bmp.GetPixelsAsync();
                using var stream = new InMemoryRandomAccessStream();
                var enc = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                enc.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bmp.PixelWidth, (uint)bmp.PixelHeight, 96, 96, buffer.ToArray());
                await enc.FlushAsync();
                stream.Seek(0);
                using var file = File.Create(Path.Combine(verify!, name + ".png"));
                await stream.AsStreamForRead().CopyToAsync(file);
            }
            void Log(string s) => File.AppendAllText(Path.Combine(verify!, "trace.txt"), s + " ");
            async Task WaitForExit()
            {
                // With animations disabled there is no storyboard to wait on. The
                // ScrollViewer template still needs a layout pass to attach its content.
                bool Ready() => pageExit == null && pageHost.Children.Count == 1 &&
                    pageHost.Children[0] is FrameworkElement { IsLoaded: true, ActualWidth: > 0 };
                for (int i = 0; i < 200 && !Ready(); i++) await Task.Delay(20);
                if (!Ready() || stagedPage != null ||
                    !pageHost.IsHitTestVisible || pageHost.Opacity != 1)
                    throw new InvalidOperationException("page exit did not finish");
            }
            async Task WaitForEntrance()
            {
                await WaitForExit();
                for (int i = 0; i < 100 && pageEntrance != null; i++) await Task.Delay(20);
                if (pageEntrance != null) throw new InvalidOperationException("page entrance did not finish");
            }
            async Task CheckModals()
            {
                Button ActionNamed(string name) => Find<Button>(activeModal!).Single(b =>
                    Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == name);
                async Task Snapshot(string name)
                {
                    await Task.Delay(350);
                    var card = (Border)activeModal!.Children[0];
                    if (!card.IsLoaded || card.ActualWidth < 280 || card.ActualHeight > root.ActualHeight ||
                        card.ActualWidth > root.ActualWidth) throw new InvalidOperationException("modal bounds");
                    await Capture("modal-" + name, card, 30);
                }
                var original = (theme, dark);
                Appearance(0, true);
                using var cancellation = new CancellationTokenSource();
                var qr = ShowLoginCode(cancellation.Cancel, out var display, out var scanned);
                display(await ImageFor("PREVIEW-QR-SELFTEST"));
                await Snapshot("qr");
                scanned();
                await ClickButton(ActionNamed("关闭"));
                if (!qr.Result.IsCompleted || !cancellation.IsCancellationRequested)
                    throw new InvalidOperationException("QR cancellation");
                var select = ChooseLoginRole([new("100000001", "cn_gf01", "", ""), new("100000002", "cn_gf01", "", "")]);
                await Snapshot("role");
                Find<ComboBox>(activeModal!).Single().SelectedIndex = 1;
                Find<CheckBox>(activeModal!).Single().IsChecked = false;
                await ClickButton(ActionNamed("确认并同步"));
                if (!select.IsCompleted || await select is not { Role.Uid: "100000002", Remember: false })
                    throw new InvalidOperationException("login selection");
                int stops = 0;
                var progress = ShowSyncProgress("增量同步", () => stops++, out var report);
                report(new("角色祈愿", 2, 60, 12));
                await Snapshot("progress");
                Draw();
                await ClickButton(ActionNamed("停止同步"));
                progress.Close();
                if (!progress.Result.IsCompleted || stops != 1 || activeModal != null || redrawAfterModal)
                    throw new InvalidOperationException("modal stop or deferred redraw");
                var done = ShowSyncResult("增量同步", new(60, 0, 60, [], null));
                await Snapshot("unchanged");
                await Capture("modal-context", root, 30);
                await ClickButton(ActionNamed("完成"));
                if (!done.Result.IsCompleted || stops != 1) throw new InvalidOperationException("modal dismiss");
                Url();
                await Snapshot("link");
                var submit = ActionNamed("获取");
                if (submit.IsEnabled) throw new InvalidOperationException("empty link");
                Find<TextBox>(activeModal!).Single().Text = "invalid";
                await Task.Delay(80);
                if (!submit.IsEnabled) throw new InvalidOperationException("link input");
                await ClickButton(submit);
                await Snapshot("error");
                await ClickButton(ActionNamed("知道了"));
                if (busy || activeModal != null) throw new InvalidOperationException("modal error recovery");
                Appearance(4, false);
                var conflict = ShowSyncResult("全量核对", new(60, 12, 47, ["1"], null));
                await Snapshot("conflict");
                conflict.Close();
                Appearance(original.theme, original.dark);
            }
            await CheckModals();
            if (Environment.GetEnvironmentVariable("MARIONETTE_VERIFY_MODALS") == "1")
            {
                File.WriteAllText(Path.Combine(verify!, "ok.txt"), "Modal tests passed.");
                Close();
                return;
            }
            for (int i = 0; i < pages.Length; i++)
            {
                Log("start-" + i);
                Navigate(i);
                await WaitForEntrance();
                await Capture($"page-{i}", delay: 180);
                if (i == 5)
                {
                    var mode = Find<ComboBox>(pageHost).Single(c => c.Name == "PlanMode");
                    var pityBox = Find<TextBox>(pageHost).Single(t => t.Name == "PlanPity");
                    var fundsBox = Find<TextBox>(pageHost).Single(t => t.Name == "PlanBudget");
                    var originalBudget = fundsBox.Text;
                    var initialPity = pityBox.Text;
                    var originalShell = root.Children[0];
                    var portrait = Find<Image>(root).FirstOrDefault(img =>
                        img.Source is BitmapImage bmp && bmp.UriSource?.LocalPath.EndsWith(Illustration) == true);
                    if (!compact && portrait == null) throw new InvalidOperationException("sidebar portrait missing");
                    bool unloaded = false;
                    if (portrait != null) portrait.Unloaded += (_, _) => unloaded = true;
                    mode.IsDropDownOpen = true;
                    await Task.Delay(250);
                    if (!mode.IsDropDownOpen || busy) throw new InvalidOperationException("planner dropdown");
                    foreach (int target in new[] { 3, 4, 5, 2, 1, 0 })
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        mode.SelectedIndex = target;
                        mode.IsDropDownOpen = false;
                        Log($"mode-{target}={watch.Elapsed.TotalMilliseconds:F1}ms");
                        await Task.Delay(140);
                        if (busy || !mode.IsLoaded || !fundsBox.IsLoaded || !pityBox.IsLoaded || unloaded ||
                            root.Children[0] != originalShell || planner!.Mode != target || fundsBox.Text != originalBudget ||
                            pityBox.Text != planner.Pity || (target == 4 && pityBox.Text != "0") ||
                            (target == 0 && pityBox.Text != initialPity) ||
                            (target == 3 && planner.Outlook?.NextCapture != 1))
                            throw new InvalidOperationException($"planner selection {target}");
                        if (target == 3) await Capture("planner-capture", delay: 80);
                        if (target == 5)
                        {
                            TextBox CounterBox(string key) => Find<TextBox>(pageHost).Single(t =>
                                Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(t) == "明光计数器 " + key);
                            var aBox = CounterBox("A");
                            var bBox = CounterBox("B");
                            var oldA = aBox.Text;
                            var oldB = bBox.Text;
                            aBox.Text = "2";
                            bBox.Text = "8";
                            await Capture("planner-counters", delay: 160);
                            if (planner.Outlook is not { NextUp: .625, NextCapture: .25 })
                                throw new InvalidOperationException("counter example");
                            var hints = Find<Button>(pageHost).Where(b =>
                                Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "明光计数器 A 和 B 是什么？").ToArray();
                            if (hints.Length != 2) throw new InvalidOperationException("counter labels");
                            foreach (var hint in hints)
                            {
                                await ClickButton(hint);
                                if (hint.Flyout is not Flyout { IsOpen: true, Content: StackPanel info } popup ||
                                    info.ActualWidth < 200 || !Find<TextBlock>(info).Any(t => t.Text.Contains("62.5%")))
                                    throw new InvalidOperationException("counter help");
                                if (hint == hints[0]) await Capture("counter-help", info, 100);
                                popup.Hide();
                                await Task.Delay(160);
                            }
                            aBox.Text = oldA;
                            bBox.Text = oldB;
                        }
                    }
                    await ClickButton(WithText("命座复盘"));
                    if (!planner!.IsReview || unloaded) throw new InvalidOperationException("review tab");
                    await ClickButton(WithText("预算推演"));
                    if (!planner.IsPlan || unloaded || root.Children[0] != originalShell)
                        throw new InvalidOperationException("planner tab");
                }
                if (i == 6)
                {
                    var help = Find<Button>(pageHost).Single(b =>
                        Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "八六折如何估算？");
                    var discountSwitch = Find<ToggleSwitch>(pageHost).Single();
                    bool setting = discountSwitch.IsOn;
                    await ClickButton(help);
                    if (help.Flyout is not Flyout { IsOpen: true } flyout || discountSwitch.IsOn != setting)
                        throw new InvalidOperationException("refund help flyout");
                    flyout.Hide();
                    await Task.Delay(180);
                    var field = Find<TextBox>(pageHost).Single(t => t.Name == "ProbabilityBudget");
                    field.Text = "500";
                    await ClickButton(WithText("4 命"));
                    var originalRows = probability.Rows;
                    var originalOptions = probability.Options;
                    var threshold = Find<TextBlock>(pageHost).Single(t => t.Text == "662");
                    var viewer = Find<ScrollViewer>(pageHost).First(v => v.Content is StackPanel);
                    await Capture("normal-500", (FrameworkElement)viewer.Content, 120);
                    discountSwitch.IsOn = true;
                    await Task.Delay(170);
                    if (field.Text != "500" || probability.Fates != "500" || probability.Converted != "预计可抽 581 抽" ||
                        probability.Required != 662 || probability.Gap != "还差 81 抽" || probability.Band != "50%～75%" ||
                        !threshold.IsLoaded || threshold.Text != "662" || originalOptions != probability.Options ||
                        !Find<TextBlock>(pageHost).Any(t => t.Text == probability.Converted && t.ActualWidth > 0))
                        throw new InvalidOperationException("refund budget conversion");
                    foreach (var referenceRow in probability.Rows)
                    {
                        var raw = WishReference.Get(referenceRow.Target.Index, 1);
                        if (!referenceRow.Values.Select(v => v.Pulls).SequenceEqual(raw.Pulls) || referenceRow.Mean != $"{raw.Mean:F2}" ||
                            !referenceRow.Values.SequenceEqual(originalRows[referenceRow.Target.Index].Values))
                            throw new InvalidOperationException("refund modified original table");
                    }
                    await Capture("refund-500", (FrameworkElement)viewer.Content, 120);
                    discountSwitch.IsOn = false;
                    if (probability.Converted != "" || probability.Gap != "还差 162 抽" || probability.Band != "25%～50%" ||
                        !threshold.IsLoaded || field.Text != "500") throw new InvalidOperationException("refund reset");
                    await ClickButton(WithText("0 命"));
                }
                if (i == 7)
                {
                    var personal = Find<ScrollViewer>(pageHost).First(v => v.Content is StackPanel);
                    await Capture("personal-full", (FrameworkElement)personal.Content, 100);
                    var filter = Find<ToggleSwitch>(pageHost).Single();
                    void CheckColumns(int count)
                    {
                        var bars = Find<Grid>(pageHost).Where(g => g.Tag is MonthColumn).ToArray();
                        if (bars.Length == 0 || bars.Sum(g => ((MonthColumn)g.Tag).Data.Count) != count ||
                            bars.Any(g => g.ActualWidth <= 0 || ((MonthColumn)g.Tag).Bar.ActualHeight <= 0))
                            throw new InvalidOperationException("personal monthly chart");
                    }
                    if (!filter.IsOn) throw new InvalidOperationException("default monthly scope");
                    int activityCount = archive.Rows.Count(r => r.PoolType is "301" or "302" or "500");
                    CheckColumns(activityCount);
                    var entries = Find<Grid>(pageHost).Select(g => g.Tag).OfType<MonthColumn>().ToArray();
                    var high = entries.MaxBy(m => m.Data.Count)!;
                    var low = entries.MinBy(m => m.Data.Count)!;
                    double barHeight = high.Bar.ActualHeight;
                    HighlightMonth(high, true);
                    await Capture("month-hover", (FrameworkElement)personal.Content, 240);
                    if (high.Readout.Text != high.Summary || high.Highlight.Opacity != 1 ||
                        high.Bar.RenderTransform is not ScaleTransform { ScaleX: > 1 } || high.Bar.ActualHeight != barHeight ||
                        !high.Summary.Contains($"{100d * high.Data.Count / activityCount:F1}%"))
                        throw new InvalidOperationException("monthly highlight");
                    HighlightMonth(high, false);
                    HighlightMonth(low, true);
                    await Task.Delay(235);
                    if (low.Readout.Text != low.Summary || low.Highlight.Opacity != 1 ||
                        (low != high && high.Highlight.Opacity != 0))
                        throw new InvalidOperationException("monthly change");
                    HighlightMonth(low, false);
                    await Task.Delay(235);
                    if (low.Readout.Text != "" || low.Highlight.Opacity != 0 || low.Bar.RenderTransform is not ScaleTransform { ScaleX: 1 })
                        throw new InvalidOperationException("monthly leave");
                    HighlightMonth(low, true);
                    filter.IsOn = false;
                    await Task.Delay(150);
                    var withStandard = activityCount + archive.Rows.Count(r => r.PoolType == "200");
                    CheckColumns(withStandard);
                    if (low.Readout.Text != "") throw new InvalidOperationException("monthly filter readout");
                    var filtered = Find<Grid>(pageHost).Select(g => g.Tag).OfType<MonthColumn>().MaxBy(m => m.Data.Count)!;
                    HighlightMonth(filtered, true);
                    if (!filtered.Readout.Text.Contains($"{100d * filtered.Data.Count / withStandard:F1}%"))
                        throw new InvalidOperationException("monthly filtered share");
                    filter.IsOn = true;
                    await Task.Delay(150);
                    CheckColumns(activityCount);
                    personal.ChangeView(null, personal.ScrollableHeight, null, true);
                    await Capture("personal-bottom", delay: 180);
                    var tile = Find<Button>(pageHost).First(b => b.Tag is ItemSummary);
                    var item = (ItemSummary)tile.Tag;
                    await ClickButton(tile);
                    await WaitForEntrance();
                    if (page != (item.Item.Kind == "角色" ? 2 : 3) || search != item.Item.Name ||
                        !Find<TextBlock>(pageHost).Any(t => t.Text == $"记录内获取 × {item.Count}"))
                        throw new InvalidOperationException("favorite collection navigation");
                }
                if (i == 4)
                {
                    var lists = Find<ItemsRepeater>(pageHost).ToArray();
                    if (lists.Length != 4) throw new InvalidOperationException("calendar columns");
                    var column = lists[0];
                    var rows = (WishCountdown[])column.ItemsSource;
                    var scroll = Find<ScrollViewer>(pageHost).Single(v => ReferenceEquals(v.Content, column));
                    if (column.TryGetElement(0) == null || column.TryGetElement(rows.Length - 1) != null)
                        throw new InvalidOperationException("calendar virtualization");
                    scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
                    await Task.Delay(300);
                    if (column.TryGetElement(rows.Length - 1) is not Button last ||
                        !Find<TextBlock>(last).Any(t => t.Text == rows[^1].Item.Name))
                        throw new InvalidOperationException("calendar last item");
                }
                if (i == 8)
                {
                    var automatic = Find<ToggleSwitch>(pageHost).Single(x =>
                        Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(x) == "启动时检查更新");
                    if (automatic.IsOn) throw new InvalidOperationException("update check must be opt-in");
                    automatic.IsOn = true;
                    if (!settingsService.Load().CheckForUpdatesAtStartup) throw new InvalidOperationException("update preference");
                    automatic.IsOn = false;
                    var check = Find<Button>(pageHost).Single(x =>
                        Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(x) == "检查更新");
                    check.StartBringIntoView();
                    await Capture("updates", delay: 500);
                    await ClickButton(check);
                    await ClickButton(Find<Button>(activeModal!).Single(b => b.Content as string == "知道了"));
                    if (busy || activeModal != null || settingsService.Load().CheckForUpdatesAtStartup)
                        throw new InvalidOperationException("manual update check");
                }
                Log("done");
            }
            // Trigger normal navigation and a burst of clicks through the actual sidebar.
            var host = pageHost;
            var initial = host.Children[0];
            await ClickButton((Button)navigationSlots[0].Child, 45);
            if (pageHost != host || page != 0) throw new InvalidOperationException("sidebar rebuilt");
            if (systemUi.AnimationsEnabled)
            {
                if (pageExit == null || host.Children[0] != initial || host.IsHitTestVisible)
                    throw new InvalidOperationException("old page removed too early");
                await Capture("transition-exit", delay: 115);
                await WaitForExit();
                await Task.Delay(50);
                if (pageEntrance == null || host.Children.Count != 1 || host.Children[0] == initial ||
                    host.Children[0].RenderTransform is not CompositeTransform move || move.TranslateY <= 0 ||
                    move.ScaleX != 1 || move.ScaleY != 1)
                    throw new InvalidOperationException("missing upward entrance");
                await Capture("transition-start", delay: 40);
                await Capture("transition", delay: 115);
                await WaitForEntrance();
                if (host.Children[0].RenderTransform is CompositeTransform || host.Children[0].Opacity != 1)
                    throw new InvalidOperationException("entrance transform retained");
                await Capture("transition-end", delay: 40);
            }
            await ClickButton((Button)navigationSlots[2].Child, 65);
            await ClickButton((Button)navigationSlots[1].Child, 55);
            await WaitForExit();
            await Task.Delay(100);
            if (systemUi.AnimationsEnabled && host.Children[0].RenderTransform is not CompositeTransform { ScaleX: 1, ScaleY: 1 })
                throw new InvalidOperationException("unexpected zoom on history");
            await ClickButton((Button)navigationSlots[3].Child);
            await WaitForEntrance();
            if (page != 3 || pageHost != host || pageEntrance != null || host.Children.Count != 1 ||
                !host.Children[0].IsHitTestVisible || host.Children[0].Opacity != 1)
                throw new InvalidOperationException("interrupted navigation");
            var current = host.Children[0];
            await ClickButton((Button)navigationSlots[3].Child);
            if (pageEntrance != null || pageExit != null || current != host.Children[0]) throw new InvalidOperationException("same page entrance");
            if ((await ImageFor("PREVIEW-QR-SELFTEST")).PixelWidth <= 0) throw new InvalidOperationException("qr");
            if (ThemeProfile.FromKey("Empress").Key != "Ayaka") throw new InvalidOperationException("ice palette migration");
            Navigate(0);
            await WaitForEntrance();
            Button WithText(string label) => Find<Button>(pageHost).First(b =>
                Find<TextBlock>(b).Any(t => t.Text.Contains(label, StringComparison.Ordinal)));
            await ClickButton(WithText("详细"), 50);
            if (systemUi.AnimationsEnabled && pageHost.Children[0].RenderTransform is not CompositeTransform { TranslateY: > 0 and <= 16 })
                throw new InvalidOperationException("details entrance");
            await WaitForEntrance();
            if (!detail || pageHost != host || pageEntrance != null) throw new InvalidOperationException("enter details");
            await ClickButton(WithText("返回总览"), 50);
            await WaitForEntrance();
            if (detail || page != 0 || pageHost != host || pageEntrance != null) throw new InvalidOperationException("leave details");
            for (int i = 0; i < themes.Length; i++)
            {
                foreach (bool night in new[] { true, false })
                {
                    Appearance(i, night);
                    VerifyThemeContrast();
                    await Capture($"theme-{i}" + (night ? "-dark" : ""));
                    var saved = new SettingsService(Path.Combine(archive.Folder, "settings.json")).Load();
                    if (saved.StyleKey != themes[i].Key || saved.Theme != (night ? "Dark" : "Light"))
                        throw new InvalidOperationException("shared settings theme");
                }
            }
            if (!compact)
            {
                var picker = Find<ComboBox>(root).Single(b => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "角色主题");
                picker.SelectedIndex = 1;
                await Task.Delay(250);
                if (Skin.Key != "Ayaka") throw new InvalidOperationException("theme picker");
                var toggle = Find<Button>(root).Single(b => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "切换到深色");
                await ClickButton(toggle);
                if (!dark || settings.Theme != "Dark" || page != 0) throw new InvalidOperationException("theme switch");
            }
            var wasShort = shortWindow;
            var wasCompact = compact;
            var wasTheme = theme;
            var wasDark = dark;
            Grid Portraits(bool night, bool small)
            {
                dark = night;
                shortWindow = small;
                return Equal(0, themes.Select((profile, i) =>
                {
                    theme = i;
                    if (!File.Exists(Asset(Illustration))) throw new InvalidOperationException(Illustration);
                    return new Border { Width = 176, Padding = new(10, 0, 10, 8), Background = Paint(RailColor), Child = ThemePortrait() };
                }).ToArray());
            }
            var headers = Rows("a a a a", 0, Portraits(true, false), Portraits(false, false),
                Portraits(true, true), Portraits(false, true));
            headers.Width = 176 * themes.Length;
            theme = wasTheme;
            dark = wasDark;
            root.Children.Clear();
            root.Children.Add(new Viewbox { Child = headers });
            await Capture("theme-headers", headers);
            if (Find<Image>(headers).Count(image => image.Source is BitmapImage { PixelWidth: > 0 }) != themes.Length * 4)
                throw new InvalidOperationException("theme illustration decode");
            shortWindow = compact = false;
            async Task<FrameworkElement> CaptureDesktop(bool night)
            {
                Appearance(0, night);
                var view = (FrameworkElement)root.Children[0];
                root.Children.Clear();
                view.Width = 1480;
                view.Height = 960;
                root.Children.Add(new Viewbox { Child = view });
                await Capture(night ? "palette-desktop" : "palette-desktop-light", view);
                return view;
            }
            await CaptureDesktop(false);
            var desktop = await CaptureDesktop(true);
            var list = Find<ScrollViewer>(desktop).Single(v => v.Tag is 0);
            var row = Find<Button>(list).First();
            if (!VisualStateManager.GoToState(row, "PointerOver", false)) throw new InvalidOperationException("record hover");
            await Capture("record-hover", desktop);

            // Show the same pool for all palettes side by side, using real WinUI controls.
            shortWindow = true;
            Grid Compare(bool night)
            {
                dark = night;
                return Equal(0, themes.Select((profile, i) =>
                {
                    theme = i;
                    if (!File.Exists(Asset(profile.Portrait))) throw new InvalidOperationException(profile.Key + " portrait");
                    var sample = ButtonOf(night ? "深色" : "浅色", () => { }, filled: true);
                    sample.BorderThickness = new(3, 0, 0, 0);
                    sample.BorderBrush = Paint(profile.Trim);
                    var heading = Row(8, Photo(profile.Portrait, 48), Text(profile.Name, 16, Ink, true));
                    var card = Rows("a *", 10, Columns("* a", heading, sample), PanelFor(0));
                    card.RequestedTheme = night ? ElementTheme.Dark : ElementTheme.Light;
                    card.Background = Paint(CanvasColor);
                    card.Padding = new(10);
                    return card;
                }).ToArray());
            }
            var palettes = Rows("* *", 0, Compare(true), Compare(false));
            palettes.Width = 284 * themes.Length;
            palettes.Height = 1060;
            root.Children.Clear();
            root.Children.Add(new Viewbox { Child = palettes });
            // Wait for the visible portraits in all twelve panels to decode before capturing.
            await Task.Delay(350);
            for (int attempt = 0; attempt < 30 && Find<Image>(palettes).Any(image =>
                image.Source is BitmapImage { PixelWidth: 0 } && image.ActualWidth > 0); attempt++)
                await Task.Delay(100);
            await Capture("palettes", palettes);
            shortWindow = wasShort;
            compact = wasCompact;
            Appearance(1, true); Navigate(0); await WaitForEntrance(); await Capture("night", delay: 180);
            for (int i = 1; i < 4; i++) { pool = i; Draw(); await Capture($"pool-{i}"); }
            pool = 0; Navigate(5); await WaitForEntrance(); await Capture("table", delay: 180);

            var ui = new UigfService();
            var data = await ui.PreflightAsync(Path.Combine(verify!, "input.json"));
            var backupBeforeImport = archive.Db.CreateBackup();
            if (!File.Exists(backupBeforeImport)) throw new InvalidOperationException("backup");
            var write = archive.Db.Insert(data.Records, data.Accounts);
            if (write.Added == 0 || archive.Db.Insert(data.Records, data.Accounts).Added != 0) throw new InvalidOperationException("import");
            var uids = data.Records.Select(r => r.Uid).Distinct().ToList();
            var path = Path.Combine(verify!, "output.json");
            await ui.ExportAsync(path, archive.Db.Snapshot(uids));
            if ((await ui.PreflightAsync(path)).Records.Count != write.Added) throw new InvalidOperationException("export");
            archive.Select(uids[0]); Navigate(0); await WaitForEntrance(); await Capture("import", delay: 180);
            if (archive.Uid != uids[0] || archive.Rows.Count != data.Counts.Where(c => c.Uid == uids[0]).Sum(c => c.Count)) throw new InvalidOperationException("account select");

            Clear();
            await Task.Delay(350);
            var clearButton = Find<Button>(activeModal!).Single(b => b.Content as string == "备份并清空");
            if (clearButton.IsEnabled) throw new InvalidOperationException("missing UID confirmation");
            Find<TextBox>(activeModal!).Single().Text = uids[0];
            await Task.Delay(100);
            if (!clearButton.IsEnabled) throw new InvalidOperationException("full UID confirmation");
            await ClickButton(Find<Button>(activeModal!).Single(b => b.Content as string == "取消"));
            if (busy || activeModal != null || archive.Uid != uids[0]) throw new InvalidOperationException("clear cancelled");

            static async Task ClickButton(Button button, int delay = 200)
            {
                var peer = new ButtonAutomationPeer(button);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
                await Task.Delay(delay);
            }
            var featured = Catalog.Resolve("10000149");
            var record = data.Records.First(r => r.Uid == uids[0] && r.GachaType == "301") with
            {
                Id = "1000000000000099999", ItemId = featured.Id, Name = featured.Name,
                RankType = "5", ItemType = "角色", Time = new DateTime(2026, 12, 23)
            };
            archive.Db.Insert([record], data.Accounts);
            archive.Select(uids[0]);
            Navigate(0);
            await Task.Delay(500);
            var originalPage = root.Children[0];
            var originalRecords = archive.Rows;
            var weaponList = Find<ScrollViewer>(root).Single(v => v.Tag is int n && n == 1);
            weaponList.ChangeView(null, 70, null, true);
            await Task.Delay(180);
            double offset = weaponList.VerticalOffset;
            if (weaponList.ScrollableHeight > 0 && offset <= 0) throw new InvalidOperationException("scroll setup");
            await ClickButton(privacyButton!);
            if (!ReferenceEquals(originalPage, root.Children[0]) || !ReferenceEquals(originalRecords, archive.Rows)
                || accountIdentityLabel?.Text != Identity || accountOptions.Any(x => x.Option.Text.Contains(x.Uid))
                || weaponList.VerticalOffset != offset) throw new InvalidOperationException("privacy refreshed dashboard");
            await Capture("privacy-avatar");
            if (!Find<Image>(root).Any(i => i.Source is BitmapImage img && img.UriSource?.LocalPath.EndsWith("10000149.png") == true && img.PixelWidth > 0))
                throw new InvalidOperationException("official avatar not decoded");
            if (Avatar("999999999").Child is not FontIcon { Glyph.Length: 1 }) throw new InvalidOperationException("fallback glyph");
            Button ViewButton() => Find<Button>(root).First(b => Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(b) == "切换列表 / 网格");
            await ClickButton(ViewButton());
            if (!tiles[0] || !weaponList.IsLoaded || weaponList.VerticalOffset != offset) throw new InvalidOperationException("other pools reset");
            await ClickButton(ViewButton());
            if (Identity != "•••••••••" || !new SettingsService(Path.Combine(archive.Folder, "settings.json")).Load().HideUid) throw new InvalidOperationException("uid privacy");
            await ClickButton(privacyButton!);
            if (Identity != uids[0]) throw new InvalidOperationException("uid privacy restore");
            Navigate(8);
            await WaitForExit();
            var status = Find<TextBlock>(root).First(t => t.Text.Contains(uids[0]) && t.Text.Contains("最近来源"));
            await ClickButton(privacyButton!);
            if (!status.IsLoaded || status.Text.Contains(uids[0])) throw new InvalidOperationException("settings UID visible");
            await Capture("settings-private");
            await ClickButton(privacyButton!);
            if (!status.Text.Contains(uids[0])) throw new InvalidOperationException("settings UID not restored");

            // Account switching and clearing only the synthetic second account; the first account must stay intact.
            int firstCount = archive.Rows.Count;
            if (uids.Count > 1)
            {
                archive.Select(uids[1]);
                int secondCount = archive.Rows.Count;
                if (archive.Uid != uids[1] || secondCount == 0) throw new InvalidOperationException("account switch");
                var cleared = archive.Db.ClearAccount(uids[1], default, () => grants.Forget(uids[1]));
                if (cleared.Deleted != secondCount || !File.Exists(cleared.BackupPath)) throw new InvalidOperationException("clear account backup");
                if (archive.Db.GetRecords(uids[0]).Count != firstCount || archive.Db.GetAccounts().Any(a => a.Uid == uids[1])) throw new InvalidOperationException("clear isolation");
                archive.Select(uids[0]);
            }

            // Exercise the actual controls rather than only rendering predefined page states.
            static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    if (child is T match) yield return match;
                    foreach (var nested in Find<T>(child)) yield return nested;
                }
            }
            if (!Find<Button>(root).Any(button =>
                Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button).Contains("不刷新祈愿记录", StringComparison.Ordinal)))
                throw new InvalidOperationException("privacy action scope");
            Navigate(5);
            await WaitForExit();
            await WaitForEntrance();
            await ClickButton(WithText("命座复盘"), 400);
            var comparison = Find<ComboBox>(root).FirstOrDefault(c => c.SelectedItem as string == uids[0]);
            if (comparison != null)
            {
                await ClickButton(privacyButton!);
                if (comparison.SelectedItem as string != "账号 1") throw new InvalidOperationException("comparison UID visible");
                await ClickButton(privacyButton!);
                if (comparison.SelectedItem as string != uids[0]) throw new InvalidOperationException("comparison selection lost");
            }
            await ClickButton(WithText("预算推演"));
            Navigate(6); await WaitForExit();
            var budgetBox = Find<TextBox>(root).Single(b => b.Name == "ProbabilityBudget");
            budgetBox.Text = "86";
            Find<ToggleSwitch>(root).Single().IsOn = false;
            await Task.Delay(350);
            if (budgetBox.Text != "86" || probability.Fates != "86" || probability.Refund) throw new InvalidOperationException("budget");
            Find<ToggleSwitch>(root).Single().IsOn = true;
            if (!probability.Refund || probability.Converted != "预计可抽 100 抽" || probability.Required != 253) throw new InvalidOperationException("refund");
            await Capture("interactive");
            probability.ChangeConstellation.Execute(probability.Constellations[0]);
            await Task.Delay(300);
            if (!probability.Constellations[0].IsSelected) throw new InvalidOperationException("row selection");
            AppWindow.Resize(new Windows.Graphics.SizeInt32(1510, 920));
            await Task.Delay(350);
            if (root.ActualWidth < 1070 && !compact) throw new InvalidOperationException("layout");
            Navigate(5); await WaitForEntrance(); await Capture("narrow", delay: 180);
            var stub = new MiyousheGameRole(uids[0], "cn_gf01", "", "");
            grants.Accept(new MiyousheGrant(new MiyousheSession("100000001", "SYNTHETIC_TEST_SESSION"), stub, true));
            if (!Connected || !grants.Saved(uids[0])) throw new InvalidOperationException("synthetic authorization");
            var settingsBeforeAuth = await File.ReadAllTextAsync(Path.Combine(archive.Folder, "settings.json"));
            if (settingsBeforeAuth.Contains("SYNTHETIC_TEST_SESSION", StringComparison.Ordinal) || settingsBeforeAuth.Contains("authkey", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("settings isolate secrets");
            Navigate(7); await WaitForEntrance(); await Capture("account", delay: 180);
            var lastMetric = Find<TextBlock>(root).Single(x => x.Text == "留下足迹的日子");
            var firstMetric = Find<TextBlock>(root).Single(x => x.Text == "档案总抽数");
            if (lastMetric.TransformToVisual(firstMetric).TransformPoint(default).Y < 50)
                throw new InvalidOperationException("personal metrics overlap");
            if (root.ActualWidth >= 820 && pageHost.TransformToVisual(root).TransformPoint(default).X + pageHost.ActualWidth > root.ActualWidth + 1)
                throw new InvalidOperationException("personal content clipped");
            var personalUid = Find<TextBlock>(pageHost).Single(t => t.Text == Identity && t.FontSize == 18);
            await ClickButton(privacyButton!);
            if (!personalUid.IsLoaded || personalUid.Text != Identity) throw new InvalidOperationException("personal privacy");
            await ClickButton(privacyButton!);
            grants.Forget(uids[0]); if (Connected || grants.Saved(uids[0])) throw new InvalidOperationException("forget");
            if (GachaLogService.TryParseCredential("https://public-operation-hk4e.mihoyo.com/gacha_info/api/getGachaLog?authkey=SYNTHETIC&region=cn_gf01") is null ||
                GachaLogService.TryParseCredential("https://example.invalid/gacha") is not null) throw new InvalidOperationException("url parser");
            File.WriteAllText(Path.Combine(verify!, "ok.txt"), $"Passed. {write.Added} records. UID switch, backup, clear-isolation, shared settings, synthetic login save/remove verified.");
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(verify!, "failed.txt"), e.ToString()); }
        Close();
    }
}
