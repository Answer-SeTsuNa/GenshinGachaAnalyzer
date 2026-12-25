using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GenshinGachaAnalyzer.WPF.Infrastructure;

/// <summary>使用参考项目原始稀有度底图；冻结后跨页面共享，避免重复解码。</summary>
public static class QualityBrushes
{
    private static readonly Dictionary<string, Brush> Cache = new();
    public static Brush Get(string rank)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(rank, out var saved)) return saved;
            string quality = rank switch { "5" => "ORANGE", "4" => "PURPLE", _ => "BLUE" };
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Resources", "Quality", $"UI_QUALITY_{quality}.png")); image.EndInit(); image.Freeze();
            var brush = new ImageBrush(image) { Stretch = Stretch.Fill }; brush.Freeze(); Cache[rank] = brush; return brush;
        }
    }
    public static Brush PullColor(double value, int maximum)
    {
        double t = Math.Clamp((value - 1) / Math.Max(1, maximum - 1), 0, 1);
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
        var brush = new SolidColorBrush(Color.FromRgb(Mix(0x09, 0xE9), Mix(0xBD, 0x5A), Mix(0x83, 0x58))); brush.Freeze(); return brush;
    }
}

/// <summary>数字颜色随前景色切换，背景进度条保留原有的抽数比例。</summary>
public sealed class PullInkConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (values is not [SolidColorBrush progress, SolidColorBrush text]) return System.Windows.DependencyProperty.UnsetValue;
        byte Tint(byte channel, byte ink) => (byte)Math.Round(channel * .61 + ink * .39);
        var c = progress.Color;
        var brush = new SolidColorBrush(Color.FromRgb(Tint(c.R, text.Color.R), Tint(c.G, text.Color.G), Tint(c.B, text.Color.B)));
        brush.Freeze();
        return brush;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
