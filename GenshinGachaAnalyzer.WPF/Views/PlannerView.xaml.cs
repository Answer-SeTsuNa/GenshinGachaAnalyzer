using System.Windows.Controls;

namespace GenshinGachaAnalyzer.WPF.Views;

public partial class PlannerView : UserControl
{
    public PlannerView() => InitializeComponent();
    private void ReturnToTop(object sender, System.Windows.RoutedEventArgs e) => Scroller.ScrollToTop();
}
