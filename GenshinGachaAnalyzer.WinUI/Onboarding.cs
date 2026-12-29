using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Storage.Pickers;
using Path = System.IO.Path;
using GuideStretch = Microsoft.UI.Xaml.Media.Stretch;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    int guideStep = -1;
    bool newProfile, compatibleIcons, animateGuide, choosingFolder;
    string guideFolder;
    string? profileError;
    readonly Dictionary<string, BitmapImage> guideImages = new();
    static readonly string[] guideSteps = ["欢迎", "图标确认", "主题", "数据与隐私", "导入记录"];

    void ShowProfileError()
    {
        var retry = ButtonOf("重试", () =>
        {
            try
            {
                OpenProfile(location.Resolve());
                profileError = null;
                RestoreAppearance();
                Draw();
                if (guideStep < 0) CheckCatalog();
            }
            catch (Exception e) { Run(() => Dialog("无法打开档案", ErrorMessages.Readable(e))); }
        }, true);
        var body = Stack(18, H1("暂时无法打开祈愿档案"), Text(profileError!, 15, Sub, wrap: true), retry);
        body.MaxWidth = 540;
        body.VerticalAlignment = V.Center;
        root.Children.Add(body);
    }

    void GoGuide(int step, bool animate = true)
    {
        if (choosingFolder || busy) return;
        guideStep = step;
        animateGuide = animate;
        Draw();
    }

    async void FinishGuide(Action? next = null, bool cancel = false)
    {
        if (guideStep < 0 || choosingFolder || busy) return;
        if (cancel) RestoreAppearance();
        else
        {
            try
            {
                if (newProfile)
                {
                    if (guideFolder != location.DefaultFolder) location.ValidateNew(guideFolder);
                    else if (!location.IsNew) throw new UserFacingException("其他窗口已经建立了档案，请重新打开木偶。");
                    OpenProfile(guideFolder);
                    location.Remember(guideFolder);
                    newProfile = false;
                }
                var updated = settings with
                {
                    StyleKey = Skin.Key, CompatibleIcons = compatibleIcons,
                    Theme = dark == (settings.Theme switch { "Dark" => true, "Light" => false, _ => SystemIsDark() })
                        ? settings.Theme : dark ? "Dark" : "Light"
                };
                if (updated != settings || !File.Exists(Path.Combine(guideFolder, "settings.json")))
                    settingsService.Save(updated);
                settings = updated;
            }
            catch (Exception e)
            {
                await Dialog("无法保存设置", e is UserFacingException ? e.Message : ErrorMessages.Readable(e));
                return;
            }
        }
        guideStep = -1;
        guideImages.Clear();
        if (!cancel) { page = pool = 0; detail = false; }
        Draw();
        CheckCatalog();
        next?.Invoke();
    }

    Button GuideButton(string label, Action action, bool primary = true)
    {
        var b = ButtonOf(label, action, primary);
        b.MinWidth = 142;
        b.Padding = new(24, 12, 24, 12);
        b.FontSize = 16;
        b.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetName(b, label);
        return b;
    }

    static T Middle<T>(T item) where T : FrameworkElement
    {
        item.HorizontalAlignment = H.Center;
        return item;
    }

    void DrawGuide()
    {
        var scene = new Grid { Width = 1040, Height = 588 };
        var light = new RadialGradientBrush { Center = new(.7,.46), GradientOrigin = new(.7,.46), RadiusX = .65, RadiusY = .8 };
        light.GradientStops.Add(new() { Color = ColorOf(Blend(CanvasColor, Accent, dark ? .135 : .09)) });
        light.GradientStops.Add(new() { Offset = 1, Color = ColorOf(CanvasColor) });
        var host = new Grid { Background = light };
        var progress = Row(10);
        for (int i = 0; i < guideSteps.Length; ++i)
        {
            if (i > 0) { var line = Rule(i <= guideStep ? Accent : Line); line.Width = 34; progress.Children.Add(line); }
            var current = i == guideStep;
            var dot = Box(Centered((i+1).ToString(), 12, current ? Primary : i < guideStep ? Accent : Sub, true),
                current ? ButtonFill : i < guideStep ? Tint : Surface, 14);
            dot.Width = dot.Height = 26;
            progress.Children.Add(Row(7, dot, Text(guideSteps[i], 14, current ? Ink : Sub, current)));
        }
        var back = ButtonOf("上一步", () => GoGuide(guideStep - 1), flat:true);
        back.Visibility = guideStep == 0 ? Visibility.Collapsed : Visibility.Visible;
        var skip = ButtonOf(newProfile ? "跳过引导" : "退出引导", () => FinishGuide(cancel: !newProfile), flat:true);
        AutomationProperties.SetName(skip, (string)skip.Content);
        var bar = Columns("* a *", back, progress, skip);
        skip.HorizontalAlignment = Right;
        bar.VerticalAlignment = Top;
        bar.Margin = new(24, 12, 24, 0);
        scene.Children.Add(bar);
        var body = guideStep switch
        {
            0 => GuideWelcome(),
            1 => GuideIcons(),
            2 => GuideThemes(),
            3 => GuidePrivacy(),
            _ => GuideImport()
        };
        body.VerticalAlignment = V.Center;
        body.Margin = new(0, 46, 0, 0);
        scene.Children.Add(body);
        var view = new Viewbox { Child = scene, Stretch = GuideStretch.Uniform };
        host.SizeChanged += (_, e) =>
        {
            view.Width = Math.Clamp(Math.Min(e.NewSize.Width, e.NewSize.Height * 1040 / 588), 720, 1420);
            view.Height = view.Width * 588 / 1040;
        };
        var scroller = Scroll(view);
        scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroller.HorizontalScrollMode = ScrollMode.Enabled;
        scroller.HorizontalContentAlignment = H.Center;
        scroller.VerticalContentAlignment = V.Center;
        host.Children.Add(scroller);
        root.Children.Add(host);
        animateGuide = false;
    }

    StackPanel GuideStack(int spacing, params FrameworkElement[] children)
    {
        var stack = Stack(spacing, children);
        if ((animateGuide || !root.IsLoaded) && systemUi.AnimationsEnabled)
        {
            var board = new Storyboard();
            for (int i = 0; i < children.Length; i++)
            {
                var move = new CompositeTransform();
                children[i].RenderTransform = move;
                children[i].Opacity = 0;
                Animate(board, children[i], "Opacity", 0, 1, 380);
                Animate(board, move, "TranslateY", 26, 0, 530);
                board.Children[2*i].BeginTime = board.Children[2*i+1].BeginTime = TimeSpan.FromMilliseconds(65*i);
            }
            stack.Loaded += (_,_) => board.Begin();
        }
        return stack;
    }

    FrameworkElement GuideWelcome()
    {
        var illustration = new Canvas { Width = 502, Height = 496, IsHitTestVisible = false };
        void Place(FrameworkElement item, double x, double y)
        {
            Canvas.SetLeft(item,x); Canvas.SetTop(item,y); illustration.Children.Add(item);
        }
        foreach (int diameter in new[] { 395, 418, 472 })
            Place(new Ellipse { Width = diameter, Height = diameter, Stroke = Paint(Accent, diameter == 418 ? (byte)125 : (byte)48) },
                251-diameter/2, 250-diameter/2);
        foreach (var (x,y,size) in new[] { (78,93,30), (119,43,18), (400,78,17), (433,326,27), (35,239,13) })
            Place(Text("✦", size, Accent), x,y);
        var portrait = new Image { Source = new BitmapImage(new Uri(Asset("Sandrone.png"))), Width = 795, Height = 487, Stretch = GuideStretch.Uniform };
        var art = new Canvas();
        Canvas.SetLeft(portrait, -177);
        Canvas.SetTop(portrait, -9);
        art.Children.Add(portrait);
        Place(new Border { Width = 472, Height = 472, CornerRadius = new(236), Child = art }, 15, 14);
        var title = Text("木偶祈愿分析", 49, Ink, true);
        title.FontFamily = new("SimSun, Microsoft YaHei UI");
        title.CharacterSpacing = 60;
        var brand = Row(13, Photo("App.rounded.png", 48), Text("欢迎使用", 18, Accent, true));
        var intro = GuideStack(24, brand, title, Text("回顾每一次出金，看看离下一次保底还有多远。\n选个喜欢的主题，开始整理你的祈愿记录。", 17, Sub),
            GuideButton("开始设置", () => GoGuide(1)));
        intro.VerticalAlignment = V.Center;
        intro.Margin = new(74,0,0,0);
        return Columns("498 502", intro, GuideStack(0, illustration));
    }

    FrameworkElement GuideIcons()
    {
        StackPanel Sample(string glyph, string label) => Stack(14,Icon(glyph,Accent,44),Centered(label,15,Sub));
        var samples = Middle(Card(Row(72, Sample("\uE713","设置"), Sample("\uE80F","主页"), Sample("\uE8B7","文件")), 36));
        var fallback = GuideButton(compatibleIcons ? "恢复默认图标" : "显示异常", () =>
        {
            compatibleIcons = !compatibleIcons;
            GoGuide(1,false);
        }, false);
        return GuideStack(22, Middle(Photo("App.rounded.png", 64)), Centered("这些图标显示正常吗？", 31, Ink, true),
            Centered(compatibleIcons ? "已换用兼容字体。如果仍看不清，也可以先继续。" : "如果看到空白或方框，点「显示异常」试试兼容字体。",16,Sub),
            samples, Middle(Row(14, fallback, GuideButton(compatibleIcons ? "使用兼容图标" : "显示正常", () => GoGuide(2)))));
    }

    FrameworkElement GuideThemes()
    {
        var cards = Row(12);
        for (var i = 0; i < themes.Length; i++)
        {
            int index = i;
            var style = themes[i];
            var palette = style.Palette(dark);
            bool selected = i == theme;
            var art = new Canvas { Width = 146, Height = 192, Background = Paint(Blend(palette.Surface,palette.Accent,.16)),
                Clip = new RectangleGeometry { Rect = new(0,0,146,192) } };
            var file = style.Key == "Gear" ? "Sandrone.png" : style.Key+".png";
            if (!guideImages.TryGetValue(file, out var source))
                guideImages[file] = source = new BitmapImage(new Uri(Asset(file))) { DecodePixelWidth = 960 };
            var img = new Image { Source = source, Width = 420, Height = 420*1320d/2154, Stretch = GuideStretch.Uniform };
            Canvas.SetLeft(img, new int[] { -151,-141,-140,-169,-148,-130 }[i]);
            Canvas.SetTop(img, 2);
            art.Children.Add(img);
            var caption = Box(Centered(style.Name, 16, selected ? Primary : palette.Ink, true), selected ? ButtonFill : palette.Surface, 0);
            caption.Height = 47;
            var button = ButtonOf(Stack(0,art,caption), () => { theme = index; GoGuide(2,false); });
            button.Padding = new(0);
            button.BorderThickness = new(2);
            button.BorderBrush = Paint(selected ? Accent : Line);
            button.CornerRadius = new(14);
            button.Resources["ButtonBorderBrushPointerOver"] = Paint(Accent);
            AutomationProperties.SetName(button,style.Name);
            cards.Children.Add(button);
        }
        var mode = GuideButton(dark ? "切换到浅色" : "切换到深色", () => { dark = !dark; GoGuide(2,false); }, false);
        return GuideStack(24, Centered("选一个喜欢的主题", 31, Ink, true),
            Centered("当前主题 · " + Skin.Name + "　随时可以在设置里更换", 16, Sub),
            Middle(cards), Middle(Row(14,mode,GuideButton("下一步", () => GoGuide(3)))));
    }

    async void PickGuideFolder()
    {
        if (choosingFolder || verify != null) return;
        choosingFolder = true;
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, Handle);
            if (await picker.PickSingleFolderAsync() is not { } folder) return;
            string candidate = Path.Combine(folder.Path, "木偶祈愿档案");
            location.ValidateNew(candidate);
            guideFolder = candidate;
            Draw();
        }
        catch (Exception e) { await Dialog("无法选择目录", e is UserFacingException ? e.Message : ErrorMessages.Readable(e)); }
        finally { choosingFolder = false; FinishVersionSwitch(); }
    }

    FrameworkElement GuidePrivacy()
    {
        var folder = Text(guideFolder, 14, Sub, wrap:true);
        folder.MaxLines = 3;
        ToolTipService.SetToolTip(folder, guideFolder);
        var action = newProfile ? ButtonOf("更改位置", PickGuideFolder) : ButtonOf("打开目录", OpenDataFolder);
        var path = GridOf("* a",18,Stack(5,H2("祈愿档案与备份"), folder), action);
        var items = Stack(16,path);
        if (newProfile && guideFolder != location.DefaultFolder)
            items.Children.Add(Link("恢复默认位置", () => { guideFolder = location.DefaultFolder; Draw(); }));
        items.Children.Add(Rule(Line));
        items.Children.Add(Stack(6,H2("登录凭据"),
            Text("登录米游社时，可以选择记住登录。令牌单独加密保存在本机，只用于米哈游官方认证，不会发给开发者。",15,Sub,wrap:true)));
        var box = Card(items,26);
        box.Width = 670;
        return GuideStack(20,Centered("数据与隐私",31,Ink,true),
            Centered(newProfile ? "记录、设置和缓存保存在本机。更改位置时，会在所选目录下新建「木偶祈愿档案」。" :
                "正在使用已有档案。重新体验引导不会移动或清空你的记录。",15,Sub),
            Middle(box), Middle(GuideButton("下一步", () => GoGuide(4))));
    }

    FrameworkElement GuideImport()
    {
        Button Method(string glyph, string title, string tip, Action start)
        {
            var b = GuideButton(title, () => FinishGuide(start), false);
            b.Content = GridOf("40 * a",14,Icon(glyph,Accent,25),Stack(3,H2(title),Text(tip,14,Sub)),Icon("\uE76C",Sub,16));
            b.HorizontalContentAlignment = H.Stretch;
            b.Width = 578;
            return Middle(b);
        }
        return GuideStack(16, Centered("从哪里获取祈愿记录？",31,Ink,true),
            Centered("选择一种方式即可。以后也可以从总览页添加账号。",16,Sub),
            Method("\uE7FC","从游戏获取","已安装国服客户端，最近在游戏里打开过祈愿历史。",Sync),
            Method("\uE77B","登录米游社获取","用手机扫码登录，选择要同步的国服角色。",Login),
            Method("\uE8E5","导入 UIGF 文件","选择从其他工具导出的 JSON 文件。",Import),
            Middle(GuideButton(newProfile || archive.Uid == null ? "先看演示档案" : "进入祈愿总览", () => FinishGuide())));
    }
}
