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
        var linha = Environment.GetCommandLineArgs();

        // Modos de verificação sem janela (--poc ou --testar-ponto-restauracao, com --saida arquivo.json).
        if (ModoSemJanela.TentarExecutar(linha) is { } codigo)
        {
            Environment.Exit(codigo);
            return;
        }

        var modoIsolado = linha.Any(a => string.Equals(a, ArgumentoTestarPontoRestauracao, StringComparison.OrdinalIgnoreCase));
        _janela = modoIsolado ? new TestePontoRestauracaoWindow() : new MainWindow();
        _janela.Activate();
    }
}
