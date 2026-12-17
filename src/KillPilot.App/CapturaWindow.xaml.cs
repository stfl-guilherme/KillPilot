using System.Text.Json;
using KillPilot.App.ViewModels;
using KillPilot.App.Views;
using KillPilot.Core.Programas;
using KillPilot.Core.Restauracao;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace KillPilot.App;

/// <summary>
/// Modo só para gerar capturas de tela e testar os diálogos: <c>--captura nome [--tema claro|escuro] [--saida arquivo.json]</c>.
/// Mostra a tela de desinstalação com dados de exemplo, SEM executar nada (nenhum desinstalador, nenhum ponto de restauração,
/// nenhuma remoção). Nomes: confirmar, remover, residuos, concluido, dialogo-protecao, dialogo-limite, dialogo-falha.
/// </summary>
public sealed partial class CapturaWindow : Window
{
    public const string Argumento = "--captura";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public CapturaWindow(string nome, string? tema, string? saida)
    {
        InitializeComponent();
        AppWindow.Resize(new SizeInt32(1100, 760));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsResizable = false;
        }

        var raiz = (FrameworkElement)Content;
        raiz.RequestedTheme = tema switch { "escuro" => ElementTheme.Dark, "claro" => ElementTheme.Light, _ => ElementTheme.Default };

        var programa = new ProgramaInstalado("7-Zip", "7-Zip 24.08 (x64)", "Igor Pavlov", "24.08", "20260105", 5_800_000, @"C:\Program Files\7-Zip",
            @"C:\Program Files\7-Zip\Uninstall.exe", null, null, OrigemRegistro.MaquinaPrograma64, @"HKLM\...\7-Zip");
        var passo = nome switch
        {
            "remover" => PassoDaDesinstalacao.Remover,
            "residuos" => PassoDaDesinstalacao.Residuos,
            "concluido" => PassoDaDesinstalacao.Concluido,
            _ => PassoDaDesinstalacao.Confirmar,
        };
        switch (nome)
        {
            case "historico":
                Quadro.Navigate(typeof(HistoricoPage), "captura");
                break;
            case "configuracoes":
                Quadro.Navigate(typeof(ConfiguracoesPage));
                break;
            default:
                Quadro.Navigate(typeof(DesinstalacaoPage), new CapturaArgs(programa, passo));
                break;
        }

        if (nome.StartsWith("dialogo-", StringComparison.Ordinal))
        {
            Quadro.Loaded += async (_, _) =>
            {
                var ponto = nome switch
                {
                    "dialogo-protecao" => new ResultadoPonto(ResultadoPontoTipo.ProtecaoDesligada, "Proteção desligada"),
                    "dialogo-limite" => new ResultadoPonto(ResultadoPontoTipo.LimiteDeFrequencia, "Limite", UltimoPontoEm: new DateTime(2026, 12, 16, 21, 40, 0)),
                    _ => new ResultadoPonto(ResultadoPontoTipo.Falhou, "O Windows devolveu o código de erro 5."),
                };
                var continuar = await DialogoDoPonto.PerguntarAsync(Quadro.XamlRoot, ponto);
                if (saida is not null)
                {
                    File.WriteAllText(saida, JsonSerializer.Serialize(new { dialogo = nome, resposta = continuar ? "Continuar sem ponto" : "Cancelar" }, Json));
                }

                Close();
            };
        }
    }
}

/// <summary>Parâmetro de navegação do modo de captura.</summary>
public sealed record CapturaArgs(ProgramaInstalado Programa, PassoDaDesinstalacao Passo);
