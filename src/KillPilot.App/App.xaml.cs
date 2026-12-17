using Microsoft.UI.Xaml;

namespace KillPilot.App;

public partial class App : Application
{
    /// <summary>Modo isolado: só cria o ponto de restauração e mostra o resultado.</summary>
    public const string ArgumentoTestarPontoRestauracao = "--testar-ponto-restauracao";

    private Window? _janela;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var modoIsolado = Environment.GetCommandLineArgs()
            .Any(a => string.Equals(a, ArgumentoTestarPontoRestauracao, StringComparison.OrdinalIgnoreCase));

        _janela = modoIsolado ? new TestePontoRestauracaoWindow() : new MainWindow();
        _janela.Activate();
    }
}
