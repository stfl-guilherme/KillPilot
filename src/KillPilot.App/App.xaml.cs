using Microsoft.UI.Xaml;

namespace KillPilot.App;

public partial class App : Application
{
#if DEBUG
    /// <summary>Modo isolado (só Debug, usado pelo verificar-host): cria o ponto de restauração e mostra o resultado.</summary>
    public const string ArgumentoTestarPontoRestauracao = "--testar-ponto-restauracao";
#endif

    private static Window? _principal;
    private Window? _janela;

    /// <summary>Aplica o tema escolhido em Configurações na janela principal.</summary>
    public static void AplicarTema(KillPilot.Core.Configuracoes.TemaDoApp tema)
    {
        if (_principal?.Content is FrameworkElement raiz)
        {
            raiz.RequestedTheme = tema switch
            {
                KillPilot.Core.Configuracoes.TemaDoApp.Claro => ElementTheme.Light,
                KillPilot.Core.Configuracoes.TemaDoApp.Escuro => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
        }
    }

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

        // Acerta itens que ficaram a meio caminho se o app caiu (só mexe no manifesto; não faz nada em simulação).
        _ = Task.Run(() =>
        {
            try
            {
                var simulacao = KillPilot.Core.Configuracoes.ConfiguracoesDoApp.Carregar(KillPilot.Core.Configuracoes.ConfiguracoesDoApp.ArquivoPadrao).Simulacao;
                KillPilot.Core.Quarentena.OperacoesDestrutivas.Criar(simulacao).ReconciliarPendentes();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // sem acesso à pasta de dados: tenta de novo na próxima abertura
            }
        });

#if DEBUG
        // Modo de captura de tela: só na build Debug (a Release distribuída não o tem).
        var linhaDeCaptura = Array.FindIndex(linha, a => string.Equals(a, "--captura", StringComparison.OrdinalIgnoreCase));
        if (linhaDeCaptura >= 0 && linhaDeCaptura + 1 < linha.Length)
        {
            string? Valor(string nome) { var i = Array.FindIndex(linha, a => string.Equals(a, nome, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < linha.Length ? linha[i + 1] : null; }
            _janela = new CapturaWindow(linha[linhaDeCaptura + 1], Valor("--tema"), Valor("--saida"));
            _janela.Activate();
            return;
        }
#endif

#if DEBUG
        var modoIsolado = linha.Any(a => string.Equals(a, ArgumentoTestarPontoRestauracao, StringComparison.OrdinalIgnoreCase));
        _janela = modoIsolado ? new TestePontoRestauracaoWindow() : new MainWindow();
#else
        _janela = new MainWindow();
#endif
        _janela.Activate();
        _principal = _janela;
        AplicarTema(KillPilot.Core.Configuracoes.ConfiguracoesDoApp.Carregar(KillPilot.Core.Configuracoes.ConfiguracoesDoApp.ArquivoPadrao).Tema);
    }
}
