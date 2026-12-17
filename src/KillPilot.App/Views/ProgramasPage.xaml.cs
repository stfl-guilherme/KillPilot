using KillPilot.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using KillPilot.Core.Programas;

namespace KillPilot.App.Views;

public sealed partial class ProgramasPage : Page
{
    /// <summary>Abaixo desta largura o painel de detalhes vira sob demanda.</summary>
    private const double LarguraParaDetalhesFixos = 1200;

    public ProgramasViewModel ViewModel { get; } = new();

    public ProgramasPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required;
        Loaded += AoCarregar;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (ViewModel.Exibidos.Count == 0)
        {
            await ViewModel.CarregarAsync();
        }
    }

    private void AoCarregar(object sender, RoutedEventArgs e)
    {
        XamlRoot.Changed += (_, _) => AtualizarPainel();
        AtualizarPainel();
    }

    private void AtualizarPainel()
    {
        var largo = XamlRoot.Size.Width >= LarguraParaDetalhesFixos;
        BotaoDetalhes.Visibility = largo ? Visibility.Collapsed : Visibility.Visible;
        var visivel = largo || BotaoDetalhes.IsChecked == true;
        PainelDetalhes.Visibility = visivel ? Visibility.Visible : Visibility.Collapsed;
        ColunaDetalhes.Width = visivel ? new GridLength(300) : new GridLength(0);
    }

    private void AoVerResiduos(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selecionado is { } item)
        {
            Frame.Navigate(typeof(ResiduosPage), new ResiduosArgs(item.Programa, ViewModel.TodosOsProgramas));
        }
    }

    private void AoDesinstalar(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selecionado is { } item)
        {
            Frame.Navigate(typeof(DesinstalacaoPage), item.Programa);
        }
    }

    private void AoAlternarDetalhes(object sender, RoutedEventArgs e) => AtualizarPainel();

    private void AoMudarBusca(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ViewModel.Busca = sender.Text;
        }
    }

    private void AoMudarFiltro(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem?.Tag is string tag && Enum.TryParse<FiltroProgramas>(tag, out var filtro))
        {
            ViewModel.Filtro = filtro;
        }
    }

    private void AoOrdenarNome(object sender, RoutedEventArgs e) => ViewModel.Ordenar(ColunaOrdenacao.Nome);

    private void AoOrdenarTamanho(object sender, RoutedEventArgs e) => ViewModel.Ordenar(ColunaOrdenacao.Tamanho);

    private void AoOrdenarData(object sender, RoutedEventArgs e) => ViewModel.Ordenar(ColunaOrdenacao.DataInstalacao);

    /// <summary>Seta da coluna ordenada (vazia nas outras).</summary>
    public static string Seta(ColunaOrdenacao atual, ColunaOrdenacao coluna, bool descendente) =>
        atual != coluna ? string.Empty : descendente ? "\uE74B" : "\uE74A";

    public static Visibility Oculto(bool valor) => valor ? Visibility.Collapsed : Visibility.Visible;
}
