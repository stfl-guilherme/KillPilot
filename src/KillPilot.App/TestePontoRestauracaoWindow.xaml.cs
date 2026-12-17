using KillPilot.Core.Quarentena;
using KillPilot.Core.Restauracao;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace KillPilot.App;

/// <summary>
/// Modo isolado (argumento --testar-ponto-restauracao): cria UM ponto de restauração e mostra o
/// resultado. Não abre a janela principal, não varre e não remove nada.
/// </summary>
public sealed partial class TestePontoRestauracaoWindow : Window
{
    public TestePontoRestauracaoWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new SizeInt32(720, 460));
        _ = ExecutarAsync();
    }

    private async Task ExecutarAsync()
    {
        var opcoes = new OpcoesQuarentena();
        var log = new LogDeOperacoes(opcoes.PastaDosLogs);
#if DEBUG
        var servico = PontoDeRestauracao.ParaVerificacaoDoHost(new RestauracaoWmi(), log);
#else
        var servico = new PontoDeRestauracao(new RestauracaoWmi(), log); // simulado: nunca cria ponto fora do fluxo protegido pela trava
#endif

        log.Info("Modo de teste do ponto de restauração iniciado (só cria o ponto; não varre nem remove nada).");
        var resultado = await Task.Run(() => servico.Criar("KillPilot: teste do ponto de restauração"));

        Anel.IsActive = false;
        Anel.Visibility = Visibility.Collapsed;
        Titulo.Text = resultado.Tipo switch
        {
            ResultadoPontoTipo.Criado => "Ponto criado com sucesso",
            ResultadoPontoTipo.ProtecaoDesligada => "Proteção do Sistema desligada",
            ResultadoPontoTipo.LimiteDeFrequencia => "Limite de frequência do Windows",
            _ => "Não foi possível criar o ponto",
        };
        Mensagem.Text = resultado.Mensagem;
        Detalhes.Text =
            $"Resultado: {resultado.Tipo}\n" +
            $"Código do Windows: {(resultado.CodigoDoWindows?.ToString() ?? "—")}\n" +
            $"Número do ponto: {(resultado.Sequencia?.ToString() ?? "—")}\n" +
            $"Último ponto existente: {(resultado.UltimoPontoEm?.ToString("dd/MM/yyyy HH:mm") ?? "—")}\n" +
            $"Log: {log.Pasta}";
        Fechar.IsEnabled = true;
    }

    private void AoFechar(object sender, RoutedEventArgs e) => Close();
}
