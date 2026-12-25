using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GenshinGachaAnalyzer.WPF.ViewModels;

namespace GenshinGachaAnalyzer.WPF.Views;

public partial class ProbabilityView : UserControl
{
    public ProbabilityView() => InitializeComponent();

    private void ToggleDetails(object sender, RoutedEventArgs e) =>
        Dispatcher.InvokeAsync(() =>
        {
            if (FullTable.IsVisible) MainScroll.ScrollToBottom();
            else MainScroll.ScrollToTop();
        }, DispatcherPriority.Loaded);

    private void ReturnToResult(object sender, RoutedEventArgs e) => MainScroll.ScrollToTop();

    private void SourceVisibility(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (Original is null) return;
        if (!(bool)e.NewValue)
        {
            Poster.Source = null;
            return;
        }
        // 使用原始文件，仅在对照时解码，避免速查表常驻大位图。
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bitmap.UriSource = new Uri("pack://application:,,,/Resources/WishReference.png");
        bitmap.EndInit();
        bitmap.Freeze();
        Poster.Source = bitmap;
        Zoom.Value = 1;
        FitWidth();
        ScheduleJump();
    }

    private void JumpToSection(object sender, RoutedEventArgs e)
    {
        if (Original.IsVisible) ScheduleJump();
    }

    private void ScheduleJump()
    {
        // 等按钮命令和布局均完成后，根据这张海报三个分区标题的相对位置定位。
        Dispatcher.InvokeAsync(() =>
        {
            if (!Original.IsVisible || DataContext is not ProbabilityViewModel vm) return;
            double start = vm.Refinement switch { 1 => .387, 5 => .693, _ => 0 };
            Original.ScrollToHorizontalOffset(0);
            Original.ScrollToVerticalOffset(Poster.ActualHeight * start);
        }, DispatcherPriority.Loaded);
    }

    private void SourceResize(object sender, SizeChangedEventArgs e) => FitWidth();
    private void ZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (Original is null || !Original.IsVisible || e.OldValue <= 0) return;
        double factor = e.NewValue / e.OldValue;
        double y = (Original.VerticalOffset + Original.ViewportHeight / 2) * factor - Original.ViewportHeight / 2;
        double x = (Original.HorizontalOffset + Original.ViewportWidth / 2) * factor - Original.ViewportWidth / 2;
        FitWidth();
        Original.ScrollToVerticalOffset(y);
        Original.ScrollToHorizontalOffset(x);
    }

    private void FitWidth()
    {
        if (Original is null || Poster is null || Original.ActualWidth < 30) return;
        Poster.Width = (Original.ActualWidth - SystemParameters.VerticalScrollBarWidth - 4) * Zoom.Value;
    }
}
