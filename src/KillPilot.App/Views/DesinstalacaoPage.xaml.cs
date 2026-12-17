using KillPilot.App.ViewModels;
using KillPilot.Core.Programas;
using KillPilot.Core.Restauracao;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace KillPilot.App.Views;

public sealed partial class DesinstalacaoPage : Page
{
    public DesinstalacaoViewModel ViewModel { get; private set; } = null!;

    public DesinstalacaoPage()
    {
        NavigationCacheMode = NavigationCacheMode.Disabled;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is ProgramaInstalado programa)
        {
            ViewModel = new DesinstalacaoViewModel(programa) { ContinuarSemPonto = PerguntarSemPontoAsync };
            InitializeComponent();
            Loaded += (_, _) => BotaoCancelar.Focus(FocusState.Programmatic); // Cancelar é o padrão
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel?.Cancelar();
        base.OnNavigatedFrom(e);
    }

    private void AoMarcar(object sender, RoutedEventArgs e) => ViewModel.AoMarcar();

    private void AoVoltar(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }

    /// <summary>Os dois casos de falha do ponto têm texto próprio. Cancelar é o botão padrão em todos.</summary>
    private async Task<bool> PerguntarSemPontoAsync(ResultadoPonto ponto)
    {
        var (titulo, texto) = ponto.Tipo switch
        {
            ResultadoPontoTipo.ProtecaoDesligada => (
                "Proteção do Sistema desligada",
                "O Windows não cria pontos de restauração porque a Proteção do Sistema está desligada. "
                + "Para ligar: Configurações do Windows > Sistema > Sobre > Proteção do sistema > escolha a unidade > Configurar > Ativar. "
                + "O KillPilot não liga isso por você.\n\nContinuar mesmo assim, sem ponto de restauração?"),
            ResultadoPontoTipo.LimiteDeFrequencia => (
                "Já existe um ponto de restauração recente",
                $"O Windows só cria um ponto a cada 24 horas por padrão. O último foi em {ponto.UltimoPontoEm:dd/MM/yyyy HH:mm}. "
                + "O KillPilot não muda essa configuração.\n\nContinuar usando o ponto existente?"),
            _ => (
                "Não foi possível criar o ponto de restauração",
                $"{ponto.Mensagem}\n\nContinuar mesmo assim, sem ponto de restauração?"),
        };
        var dialogo = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = titulo,
            Content = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Cancelar",
            CloseButtonText = "Continuar sem ponto",
            DefaultButton = ContentDialogButton.Primary,
        };
        var resposta = await dialogo.ShowAsync();
        return resposta != ContentDialogResult.Primary;
    }
}
