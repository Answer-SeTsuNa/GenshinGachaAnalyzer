namespace GenshinGachaAnalyzer.WinUI;

internal sealed partial class Shell
{
    string TeaRail => dark ? "201E21" : "F6F0E6";

    // Keep the warm light near the tea service and let it fall away behind the data.
    Brush TeaBackdrop()
    {
        var wash = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, .66) };
        wash.GradientStops.Add(new() { Color = ColorOf(dark ? "403532" : "EFE0CB") });
        wash.GradientStops.Add(new() { Offset = .52, Color = ColorOf(CanvasColor) });
        wash.GradientStops.Add(new() { Offset = 1, Color = ColorOf(dark ? "1C1C26" : "E7E5EC") });
        return wash;
    }

    string RailColor => Skin.Key == "Gear" ? TeaRail : Blend(CanvasColor, Surface, .45);
    string Illustration => Skin.Key == "Gear" ? "Sandrone.png" : Skin.Key + ".png";

    // The official PC canvases are all 2154 x 1320. Frame each face separately
    // at both sidebar heights, leaving the left side clear for the app title.
    (double Scale, double X, double Y) PortraitFrame() => (Skin.Key, shortWindow) switch
    {
        ("Gear", false) => (.164, -78, -2),
        ("Gear", true) => (.105, 3, -2),
        ("Ayaka", false) => (.174, -80, 4),
        ("Ayaka", true) => (.112, -1, 3),
        ("Klee", false) => (.162, -80, 3),
        ("Klee", true) => (.105, -5, 1),
        ("Zhongli", false) => (.187, -122, -6),
        ("Zhongli", true) => (.122, -27, -3),
        ("Furina", false) => (.17, -86, 5),
        ("Furina", true) => (.107, -4, 4),
        ("Varesa", false) => (.162, -65, 3),
        ("Varesa", true) => (.108, -1, 2),
        _ => throw new InvalidOperationException(Skin.Key)
    };

    FrameworkElement ThemePortrait()
    {
        double height = shortWindow ? 73 : 140;
        var (scale, x, y) = PortraitFrame();
        var backdrop = Skin.Key == "Gear" ? (dark ? "3D3431" : "E9D9C3")
            : Blend(RailColor, Accent, dark ? .12 : .08);
        var panel = new Grid
        {
            Height = height, Margin = new(-10, 0, -10, 0), IsHitTestVisible = false,
            Background = Paint(backdrop),
            Clip = new RectangleGeometry { Rect = new(0, 0, 176, height) }
        };
        var scene = new Canvas();
        var ring = new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Width = 143, Height = 143, Stroke = Paint(Skin.Trim, 155), StrokeThickness = 1
        };
        Canvas.SetLeft(ring, 74);
        Canvas.SetTop(ring, shortWindow ? -34 : 12);
        scene.Children.Add(ring);
        var portrait = new Image
        {
            Width = 2154 * scale, Height = 1320 * scale,
            Source = new BitmapImage(new Uri(Asset(Illustration))) { DecodePixelWidth = 1077 },
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform
        };
        Canvas.SetLeft(portrait, x);
        Canvas.SetTop(portrait, y);
        scene.Children.Add(portrait);
        panel.Children.Add(scene);
        if (Skin.Key != "Gear")
        {
            // Hide protruding weapons and costume details behind the title.
            var wash = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
            wash.GradientStops.Add(new() { Offset = .395, Color = ColorOf(backdrop) });
            wash.GradientStops.Add(new() { Offset = .52, Color = ColorOf(backdrop, 0) });
            panel.Children.Add(new Border { Background = wash });
        }
        var fade = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        fade.GradientStops.Add(new() { Offset = shortWindow ? .78 : .68, Color = ColorOf(RailColor, 0) });
        fade.GradientStops.Add(new() { Offset = 1, Color = ColorOf(RailColor) });
        panel.Children.Add(new Border { Background = fade });

        var name = Text("木偶", shortWindow ? 20 : 24, Ink, true);
        name.FontFamily = new("SimSun, Microsoft YaHei UI");
        name.CharacterSpacing = 110;
        var subtitle = Text("祈愿分析", 12, Accent);
        subtitle.CharacterSpacing = 160;
        var title = Stack(2, name, subtitle);
        title.HorizontalAlignment = Left;
        title.VerticalAlignment = Top;
        title.Margin = new(16, shortWindow ? 10 : 23, 0, 0);
        panel.Children.Add(title);
        return panel;
    }
}
