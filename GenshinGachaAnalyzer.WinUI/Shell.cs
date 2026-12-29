global using GenshinGachaAnalyzer.WinUI.ViewModels;
global using GenshinGachaAnalyzer.WinUI.Services;
global using GenshinGachaAnalyzer.Core.Helpers;
global using Microsoft.UI.Xaml;
global using Microsoft.UI.Xaml.Controls;
global using Microsoft.UI.Xaml.Media;
global using Microsoft.UI.Xaml.Media.Imaging;
global using Microsoft.UI.Text;
global using GenshinGachaAnalyzer.Core.Models;
global using GenshinGachaAnalyzer.Core.Services;
global using static Microsoft.UI.Xaml.HorizontalAlignment;
global using static Microsoft.UI.Xaml.VerticalAlignment;
global using H = Microsoft.UI.Xaml.HorizontalAlignment;
global using V = Microsoft.UI.Xaml.VerticalAlignment;
using Microsoft.UI.Windowing;
using Microsoft.Win32;
using Windows.UI;
using Windows.Graphics;
using Microsoft.UI.Xaml.Media.Animation;
using System.Runtime.InteropServices;

namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell : Window
{
    static readonly ThemeProfile[] themes = [..ThemeProfile.All];
    static readonly (string title,string glyph)[] pages=[
        ("总览","\uE80F"),("历史","\uE81C"),("角色","\uE716"),("武器","\uE945"),("复刻日历","\uE787"),
        ("祈愿规划","\uE9D2"),("概率速查","\uE9F9"),("我的","\uE77B"),("设置","\uE713")];
    readonly Grid root = new();
    Archive archive = null!;
    Infrastructure.RuntimeArtworkCache artwork = null!;
    readonly string? verify;
    SettingsService settingsService = null!;
    readonly ProfileLocation location;
    UserSettings settings = new();
    int page,theme,pool;
    bool dark=true,compact,busy,hide,detail,shortWindow;
    ThemeProfile Skin=>themes[theme];
    ThemeColors Colors => Skin.Palette(dark);
    string Ink => Colors.Ink;
    string CanvasColor => Colors.Canvas;
    string Surface => Colors.Surface;
    string Raised => Colors.Raised;
    string Sub => Blend(Surface, Ink, .74);
    string Line => Blend(Surface, Ink, .15);
    string Accent => Colors.Accent;
    string Tint => Blend(Surface, Accent, dark ? .16 : .11);
    bool ReverseButton => dark && Skin.ReverseButtonAtNight;
    string ButtonFill => ReverseButton ? Skin.ButtonInk : Skin.ButtonFill;
    string Primary => ReverseButton ? Skin.ButtonFill : Skin.ButtonInk;
    string ButtonShade => ColorOf(Primary).G > 128 ? "000000" : "FFFFFF";
    string Purple => dark ? "CFBCFF" : "684791";
    string Gold => dark ? "F2D6A0" : "80510C";

    public Shell()
    {
        Title = "木偶祈愿分析";
        ExtendsContentIntoTitleBar = false;
        SystemBackdrop = new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.BaseAlt };
        AppWindow.SetIcon(Asset("App.ico"));
        verify = Environment.GetEnvironmentVariable("MARIONETTE_VERIFY");
        string? isolated = verify is null ? null : Path.GetFullPath(Path.Combine(verify, "isolated"));
        if (isolated is not null && (string.Equals(isolated.TrimEnd(Path.DirectorySeparatorChar), AppPaths.DataDirectory.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) || !new ProfileLocation(isolated).IsNew))
            throw new InvalidOperationException("验收目录必须是新的隔离目录，不能使用真实档案。");
        location = new(isolated ?? AppPaths.DataDirectory);
        login = new(client);
        grants = new(verify is null ? AppPaths.LoginDirectory : Path.Combine(isolated!, "sessions"), login);
        Closed += (_, _) => client.Dispose();
        newProfile = location.IsNew;
        guideFolder = location.DefaultFolder;
        if (!newProfile)
        {
            try { OpenProfile(location.Resolve()); }
            catch (Exception e) when (e is UserFacingException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                profileError = e is UserFacingException ? e.Message : "档案位置不可用，请检查磁盘与目录权限后重试。";
            }
        }
        guideStep = newProfile || Environment.GetCommandLineArgs().Contains("--welcome") ? 0 : -1;
        RestoreAppearance();
        var area = DisplayArea.Primary.WorkArea;
        if (Environment.GetEnvironmentVariable("MARIONETTE_DISPLAY")?.Split(',') is [var x, var y] && int.TryParse(x, out int left) && int.TryParse(y, out int top))
            area = DisplayArea.GetFromPoint(new PointInt32(left + 10, top + 10), DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min(area.Width - 60, area.Width > 3000 ? 2240 : 1450);
        var height = Math.Min(area.Height - 64, (int)(width * .68));
        // 先切换目标屏的 DPI，再按该屏工作区设置实际窗口大小。
        AppWindow.Move(new PointInt32(area.X + 10, area.Y + 10));
        var bounds = new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
        AppWindow.MoveAndResize(bounds);
        Content = root;
        Draw();
        root.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width <= 0 || e.NewSize.Height <= 0) return;
            bool small = settings.CompactSidebar || e.NewSize.Width < 1260;
            bool low = e.NewSize.Height < 760;
            bool redraw = compact != small || shortWindow != low;
            compact = small;
            shortWindow = low;
            if (redraw && guideStep < 0 && profileError == null) Draw();
        };
        if (verify != null) root.Loaded += Verify;
        else root.Loaded += (_, _) =>
        {
            if (guideStep < 0 && profileError == null) CheckCatalog();
            CheckUpdatesOnStartup();
        };
        ConfigureVersionSwitch();
    }

    bool switchRequested;
    void ConfigureVersionSwitch()
    {
        // The installed app can also be started directly. Only the launcher in
        // this installation asks its own process to relinquish the archive.
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        if (folder.Parent?.Name != "versions" || folder.Parent.Parent is not { } home ||
            !File.Exists(Path.Combine(home.FullName, "Launcher.exe"))) return;
        var request = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Muou.Switch." + Environment.ProcessId);
        var queue = DispatcherQueue;
        var wait = ThreadPool.RegisterWaitForSingleObject(request, (_, _) =>
            queue.TryEnqueue(() => { switchRequested = true; FinishVersionSwitch(); }), null, Timeout.Infinite, true);
        Closed += (_, _) => { wait.Unregister(null); request.Dispose(); };
        var signal = Environment.GetEnvironmentVariable("MARIONETTE_READY");
        Environment.SetEnvironmentVariable("MARIONETTE_READY", null);
        bool restored = Environment.GetEnvironmentVariable("MARIONETTE_RESTORED") == "1";
        Environment.SetEnvironmentVariable("MARIONETTE_RESTORED", null);
        root.Loaded += OnWindowReady;
        void OnWindowReady(object sender, RoutedEventArgs args)
        {
            root.Loaded -= OnWindowReady;
            if (signal != null && signal.StartsWith(@"Local\Muou.Ready.", StringComparison.Ordinal)
                && EventWaitHandle.TryOpenExisting(signal, out var ready))
            {
                using (ready) ready.Set();
            }
            if (restored && verify == null)
                Run(() => Dialog("已恢复上一版", "新版未能启动，已回到上次可用的版本。你可以继续使用，稍后重新安装更新。"));
        }
    }

    void FinishVersionSwitch()
    {
        if (!switchRequested || busy || activeModal != null || choosingFolder) return;
        switchRequested = false;
        DispatcherQueue.TryEnqueue(() => Close());
    }
    void OpenProfile(string folder)
    {
        settingsService = new(Path.Combine(folder, "settings.json"));
        try { settings = settingsService.Load(); } catch (UserFacingException) { settings = new(); }
        archive = new(folder);
        artwork = new(folder, verify is null);
        catalogUpdate = new(client, Path.Combine(folder, "catalog", "snapshot.json"));
        if (catalogUpdate.LoadCache(archive.Catalog) is { } snapshot) { archive.Catalog.Apply(snapshot); archive.Select(archive.Uid); }
        DiagnosticLog.Configure(Path.Combine(folder, "logs"));
        DiagnosticLog.Info("启动 " + typeof(Shell).Assembly.GetName().Version!.ToString(3) + " · WinUI 3");
        DiagnosticLog.Info("数据目录：" + folder);
        guideFolder = folder;
    }

    void RestoreAppearance()
    {
        theme = Array.IndexOf(themes, ThemeProfile.FromKey(settings.StyleKey));
        dark = settings.Theme switch { "Dark" => true, "Light" => false, _ => SystemIsDark() };
        hide = settings.HideUid;
        compact = settings.CompactSidebar || (root.ActualWidth > 0 && root.ActualWidth < 1260);
        compatibleIcons = settings.CompatibleIcons;
    }

    static bool SystemIsDark()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int value && value == 0; }
        catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; }
    }
    static string Asset(string file) => Path.Combine(AppContext.BaseDirectory, "Assets", file);
    static Color ColorOf(string hex, byte a = 255) => Color.FromArgb(a, Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
    static SolidColorBrush Paint(string hex, byte a = 255) => new(ColorOf(hex, a));
    static string Blend(string x, string y, double ratio)
    {
        var a = ColorOf(x); var b = ColorOf(y);
        int Mix(int from, int to) => (int)Math.Round(from * (1 - ratio) + to * ratio);
        return $"{Mix(a.R, b.R):X2}{Mix(a.G, b.G):X2}{Mix(a.B, b.B):X2}";
    }
    TextBlock Text(string text, double size = 14, string? color = null, bool bold = false, bool wrap = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = Paint(color ?? Ink),
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = V.Center
    };
    FontIcon Icon(string glyph, string color, int size = 17) => new() { Glyph = glyph, FontSize = size, Foreground = Paint(color), FontFamily = new(compatibleIcons ? "Segoe MDL2 Assets" : "Segoe Fluent Icons, Segoe MDL2 Assets") };
    static StackPanel Stack(double gap, params UIElement[] children)
    {
        var s = new StackPanel { Spacing = gap }; foreach (var child in children) s.Children.Add(child); return s;
    }
    static StackPanel Row(double gap, params UIElement[] children) { var s = Stack(gap, children); s.Orientation = Orientation.Horizontal; s.VerticalAlignment = V.Center; return s; }
    static Grid Columns(string widths, params UIElement[] elements)
    {
        var g = new Grid();
        foreach (string v in widths.Split(' ')) g.ColumnDefinitions.Add(new()
        {
            Width = v switch
            {
                "a" => GridLength.Auto,
                "*" => new(1, GridUnitType.Star),
                _ when v.EndsWith('*') => new(int.Parse(v[..^1]), GridUnitType.Star),
                _ => new(double.Parse(v))
            }
        });
        for (int i = 0; i < elements.Length; i++) { Grid.SetColumn((FrameworkElement)elements[i], i); g.Children.Add(elements[i]); }
        return g;
    }
    static Border Box(UIElement child, string fill, int radius = 12, double pad = 0) => new() { Child = child, CornerRadius = new(radius), Padding = new(pad), Background = Paint(fill) };
    Border Card(UIElement child, int pad = 16)
    {
        var b = Box(child, Surface, 13, pad); b.BorderThickness = new(1); b.BorderBrush = Paint(Accent, dark ? (byte)51 : (byte)45); b.Background=Paint(Surface,(byte)(opacity*255)); return b;
    }
    static Image Photo(string file, double size) => new() { Source = new BitmapImage(new Uri(Asset(file))), Width = size, Height = size, Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill };
    void LoadArtwork(Border frame, UIElement fallback, string group, string file, params string?[] urls)
    {
        void Show(string path, bool installed)
        {
            var image = new Image { Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform };
            image.ImageFailed += (_, _) =>
            {
                frame.Child = fallback;
                if (installed) _ = TryCacheAsync();
            };
            image.Source = new BitmapImage(new Uri(path)) { DecodePixelWidth = group == "Items" ? 192 : 1080 };
            frame.Child = image;
        }
        async Task TryCacheAsync()
        {
            try
            {
                if (await artwork.ResolveAsync(group, file, urls) is { } path) Show(path, false);
            }
            catch (Exception error) { DiagnosticLog.Error("图片加载失败", error); }
        }
        if (Path.GetFileName(file) != file || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;
        if (File.Exists(Asset(file))) Show(Asset(file), true);
        else _ = TryCacheAsync();
    }
    Border Avatar(string id,int size=40){
        var item=archive.Catalog.Resolve(id);
        var quality=item.Rank switch{"5"=>"ORANGE","4"=>"PURPLE",_=>"BLUE"};
        var path=Asset("UI_QUALITY_"+quality+".png");
        var fallback = Icon("\uE946", "FFFFFF", Math.Min(size / 2, 20));
        var frame=Box(fallback,Raised,6);
        if (id.Length is > 0 and <= 20 && id.All(char.IsAsciiDigit))
            LoadArtwork(frame, fallback, "Items", id+".png", item.Icon);
        ToolTipService.SetToolTip(frame, item.Name);
        if(File.Exists(path))frame.Background=new ImageBrush{ImageSource=new BitmapImage(new Uri(path)),Stretch=Microsoft.UI.Xaml.Media.Stretch.Fill};
        frame.Height=frame.Width=size;return frame;
    }
    Button ButtonOf(object content, Action click, bool filled = false, bool flat = false)
    {
        var b = new Button { Content = content, CornerRadius = new(8), Padding = new(11, 7, 11, 7), VerticalAlignment = V.Center, Foreground = Paint(filled ? Primary : Ink) };
        if (filled || flat) { b.Background = Paint(filled ? ButtonFill : Surface, filled ? (byte)255 : (byte)0); b.BorderThickness = new(0); }
        if (filled)
        {
            b.Resources["ButtonBackgroundPointerOver"] = Paint(Blend(ButtonFill, ButtonShade, .12));
            b.Resources["ButtonBackgroundPressed"] = Paint(Blend(ButtonFill, ButtonShade, .23));
            b.Resources["ButtonForegroundPointerOver"] = Paint(Primary);
            b.Resources["ButtonForegroundPressed"] = Paint(Primary);
        }
        if (!flat && !filled)
        {
            b.Background = Paint(Raised);
            b.BorderBrush = Paint(Accent, 36);
        }
        b.Click += (_, _) => click(); return b;
    }
    Button Link(string label, Action click) => ButtonOf(Row(6, Text(label, 13, Accent, true), Icon("\uE76C", Accent, 11)), click, flat: true);
    ToggleSwitch ThemedSwitch(bool isOn)
    {
        var filter = new ToggleSwitch { IsOn = isOn, OnContent = "", OffContent = "", MinWidth = 0 };
        foreach (string state in new[] { "", "PointerOver", "Pressed" })
        {
            filter.Resources["ToggleSwitchFillOn" + state] = Paint(ButtonFill);
            filter.Resources["ToggleSwitchStrokeOn" + state] = Paint(ButtonFill);
            filter.Resources["ToggleSwitchKnobFillOn" + state] = Paint(Primary);
        }
        return filter;
    }
    Button Tool(string glyph, string tip, Action click)
    {
        var b = ButtonOf(Icon(glyph, Ink), click, flat: true); b.Padding = new(10);
        ToolTipService.SetToolTip(b, tip); Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, tip); return b;
    }
    Border Chip(string s, string? fill = null, string? ink = null)
    {
        var b = Box(Text(s, 12, ink ?? Accent, true), fill ?? Tint, 6); b.Padding = new(9, 4, 9, 4); b.VerticalAlignment = V.Center; b.HorizontalAlignment = Left; return b;
    }
    static Border Rule(string color) => new() { Height = 1, Background = Paint(color) };
}
