using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using GenshinGachaAnalyzer.Core.Services;

namespace GenshinGachaAnalyzer.WPF.Services;

/// <summary>跟随系统默认应用主题；原生 DWM 材质由系统合成，不使用低性能的透明分层窗口。</summary>
public static class ThemeService
{
    public static string Preference { get; private set; } = "System";
    public static bool IsDark { get; private set; }
    public static event Action? Changed;
    private static bool _listening;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, NativeAppearance> NativeStates = new();
    private sealed class NativeAppearance
    {
        public int Dark = -1, CaptionColor = -1, TextColor = -1;
        public bool? Acrylic;
        public bool Moving;
        public int Backdrop = -1;
    }
    public static string StyleKey { get; private set; } = "Gear";
    public static UserSettings Appearance { get; private set; } = new();
    public static bool SupportsAcrylic => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
    public static void Configure(UserSettings settings) { Appearance = settings; Apply(settings.Theme, settings.StyleKey); }
    public static void Apply(string preference, string? styleKey = null)
    {
        string previousStyle = StyleKey;
        bool previousDark = IsDark;
        StyleKey = styleKey ?? StyleKey;
        var profile = ThemeProfile.All.FirstOrDefault(p => p.Key == StyleKey) ?? ThemeProfile.All[0];
        StyleKey = profile.Key;
        Preference = preference is "Light" or "Dark" ? preference : "System";
        bool dark = Preference == "Dark" || Preference == "System" && SystemIsDark();
        IsDark = dark;
        static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
        static string Surface(Color color, double opacity) =>
            Color.FromArgb((byte)Math.Round(255 * opacity), color.R, color.G, color.B).ToString();

        var accent = Parse(dark ? profile.NightAccent : profile.Accent);
        var canvas = dark ? Mix(Parse(profile.DarkBackground), Parse("#161922"), .58)
                          : Mix(Parse(profile.LightBackground), Parse("#F2F4F8"), .45);
        var panel = dark ? Mix(canvas, Colors.White, .055) : Colors.White;
        var ink = Parse(dark ? "#F4F5FA" : "#202430");
        double opacity = Appearance.SemiTransparent ? Appearance.PanelOpacity : 1;
        var colors = new Dictionary<string, string>
        {
            ["Background"] = canvas.ToString(),
            ["WindowTint"] = Surface(canvas, 0),
            ["RailSurface"] = Surface(Mix(canvas, panel, .45), opacity),
            ["Panel"] = Surface(panel, opacity),
            ["PanelRaised"] = Mix(panel, ink, dark ? .055 : .034).ToString(),
            ["Line"] = Mix(panel, ink, dark ? .16 : .14).ToString(),
            ["CardEdge"] = Surface(ink, dark ? .078 : .088),
            ["Hover"] = Surface(ink, .065),
            ["Text"] = ink.ToString(),
            ["Muted"] = Mix(panel, ink, dark ? .69 : .68).ToString(),
            ["Gold"] = accent.ToString(),
            ["Error"] = dark ? "#FF9C9C" : "#B84D4D",
            ["Selected"] = Mix(panel, accent, dark ? .16 : .13).ToString(),
            ["SelectedText"] = dark ? accent.ToString() : Mix(accent, ink, .28).ToString(),
            ["PrimaryText"] = dark ? "#171A20" : "#FFFFFF",
            ["QualityGold"] = dark ? "#E1BC7C" : "#966421",
            ["QualityPurple"] = dark ? "#C3A9ED" : "#7953A1"
        };
        foreach (var (key, value) in colors)
        {
            var color = (Color)ColorConverter.ConvertFromString(value);
            // 透明度滑块只更新变化的画刷，避免所有缓存页面的动态资源一并失效。
            if (Application.Current.Resources[key] is SolidColorBrush current && current.Color == color) continue;
            var brush = new SolidColorBrush(color); brush.Freeze();
            Application.Current.Resources[key] = brush;
        }
        if (previousStyle != StyleKey || previousDark != IsDark || Application.Current.Resources["ThemeDrawing"] is not Drawing)
        {
            Application.Current.Resources["ThemeDrawing"] = ThemeArtwork.Create(profile.Key, accent);
            Application.Current.Resources["ThemeWatermark"] = ThemeArtwork.CreateWatermark(profile.Key, accent);
        }
        var corner = new CornerRadius(14);
        if (!Equals(Application.Current.Resources["ThemeCorner"], corner)) Application.Current.Resources["ThemeCorner"] = corner;
        if (!_listening) { SystemEvents.UserPreferenceChanged += SystemChanged; _listening = true; }
        foreach (Window window in Application.Current.Windows) ApplyWindow(window);
        Changed?.Invoke();
    }
    private static bool SystemIsDark()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int value && value == 0; }
        catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; }
    }
    private static void SystemChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Preference == "System") Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            // WM_SETTINGCHANGE 还包含输入法、叠加层和其他系统设置通知。
            // 仅实际日夜变化时重绘，避免通知触发重复资源/DWM 更新。
            if (Preference == "System" && SystemIsDark() != IsDark) Apply("System");
        });
    }
    public static void ApplyWindow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle; if (handle == IntPtr.Zero) return;
        var state = NativeStates.GetOrCreateValue(window);
        int dark = IsDark ? 1 : 0;
        if (state.Dark != dark && DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) == 0) state.Dark = dark;
        var background = ((SolidColorBrush)Application.Current.Resources["Background"]).Color;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            // 玻璃背景可能透出深色桌面，不能只切换浅色按钮；标题栏固定使用主题底色。
            int caption = ColorRef(background);
            int text = ColorRef(((SolidColorBrush)Application.Current.Resources["Text"]).Color);
            if (state.CaptionColor != caption && DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int)) == 0)
                state.CaptionColor = caption;
            if (state.TextColor != text && DwmSetWindowAttribute(handle, 36, ref text, sizeof(int)) == 0)
                state.TextColor = text;
        }
        if (window is not Views.MainWindow) return;
        bool requested = Appearance.Acrylic && SupportsAcrylic;
        if (state.Acrylic == requested)
        {
            // 实色回退也应随日夜/角色更新，避免合成目标保留上一款主题的颜色。
            if (!requested && HwndSource.FromHwnd(handle)?.CompositionTarget is { } opaqueTarget)
                opaqueTarget.BackgroundColor = background;
            return;
        }
        // 参考 FufuLauncher 的 DesktopAcrylicBackdrop + 独立遮罩结构。
        // WPF 使用同类 DWM Desktop Acrylic，不混用旧式 AccentPolicy，也不在拖动时改实色。
        int backdrop = requested ? 3 : 1;
        bool acrylic = false;
        if (SupportsAcrylic && DwmSetWindowAttribute(handle, 38, ref backdrop, sizeof(int)) == 0)
        { state.Backdrop = backdrop; acrylic = requested; }
        state.Acrylic = requested;
        window.SetResourceReference(Window.BackgroundProperty, acrylic ? "WindowTint" : "Background");
        int inset = acrylic ? -1 : 0;
        var margin = new Margins { Left = inset, Right = inset, Top = inset, Bottom = inset };
        DwmExtendFrameIntoClientArea(handle, ref margin);
        if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target)
            target.BackgroundColor = acrylic ? Colors.Transparent : background;
    }
    internal static void SetInteractiveMove(Window window, bool moving)
    {
        var state = NativeStates.GetOrCreateValue(window);
        if (state.Moving == moving) return;
        // 移动不再改变材质或背景颜色，遮罩滑块在启动、静止和拖动时使用同一层。
        state.Moving = moving;
    }
    internal static bool IsInteractiveMove(Window window) => NativeStates.GetOrCreateValue(window).Moving;
    internal static (int Background, int Text) AppliedCaptionColors(Window window)
    {
        var state = NativeStates.GetOrCreateValue(window);
        return (state.CaptionColor, state.TextColor); // 仅缓存 DwmSetWindowAttribute 成功的值。
    }
    private static int ColorRef(Color color) => color.R | color.G << 8 | color.B << 16;
    public static void Stop()
    {
        if (_listening) SystemEvents.UserPreferenceChanged -= SystemChanged;
        _listening = false;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
}
