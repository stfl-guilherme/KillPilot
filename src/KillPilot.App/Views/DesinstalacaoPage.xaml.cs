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
        if (e.Parameter is CapturaArgs captura)
        {
            ViewModel = new DesinstalacaoViewModel(captura.Programa);
            ViewModel.PrepararParaCaptura(captura.Passo);
            InitializeComponent();
        }
        else if (e.Parameter is ProgramaInstalado programa)
        {
            ViewModel = new DesinstalacaoViewModel(programa) { ContinuarSemPonto = ponto => DialogoDoPonto.PerguntarAsync(XamlRoot, ponto) };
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


}
