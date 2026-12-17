using KillPilot.Core.Desinstalacao;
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
            ViewModel = new DesinstalacaoViewModel(programa)
            {
                ContinuarSemPonto = ponto => DialogoDoPonto.PerguntarAsync(XamlRoot, ponto),
                PerguntarEsperarMais = PerguntarEsperarMaisAsync,
            };
            InitializeComponent();
            // Ao trocar de passo, o foco vai para o título do novo passo.
            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DesinstalacaoViewModel.Passo))
                {
                    DispatcherQueue.TryEnqueue(() => TituloDoPasso.Focus(FocusState.Programmatic));
                }
            };
            Loaded += (_, _) => BotaoCancelar.Focus(FocusState.Programmatic); // Cancelar é o padrão
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel?.Cancelar();
        base.OnNavigatedFrom(e);
    }

    /// <summary>Tempo-limite do desinstalador: lista os processos e pergunta. Parar de esperar é o padrão (nada é encerrado).</summary>
    private Task<bool> PerguntarEsperarMaisAsync(IReadOnlyList<ProcessoNoJob> processos)
    {
        var tcs = new TaskCompletionSource<bool>();
        DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                tcs.SetResult(await DialogoDeEspera.PerguntarAsync(XamlRoot, processos));
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });
        return tcs.Task;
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
