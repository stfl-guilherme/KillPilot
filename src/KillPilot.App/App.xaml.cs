using Microsoft.UI.Xaml;

namespace KillPilot.App;

public partial class App : Application
{
    private Window? _janela;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _janela = new MainWindow();
        _janela.Activate();
    }
}
