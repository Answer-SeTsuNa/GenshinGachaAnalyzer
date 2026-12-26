using Microsoft.UI.Xaml;

namespace GenshinGachaAnalyzer.WinUI;

public partial class App : Application
{
    private Shell? window;
    public App() => InitializeComponent();
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var check = Environment.GetEnvironmentVariable("MARIONETTE_VERIFY");
        if (check != null) UnhandledException += (_, e) => File.WriteAllText(Path.Combine(check, "error.txt"), e.Exception.ToString());
        try
        {
            window = new Shell();
            window.Activate();
        }
        catch (Exception ex) when (check != null) { File.WriteAllText(Path.Combine(check, "error.txt"), ex.ToString()); Exit(); }
    }
}
