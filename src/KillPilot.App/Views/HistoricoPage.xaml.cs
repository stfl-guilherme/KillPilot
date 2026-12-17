using KillPilot.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace KillPilot.App.Views;

public sealed partial class HistoricoPage : Page
{
    public HistoricoViewModel ViewModel { get; } = new();

    public HistoricoPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
#if DEBUG
        if (e.Parameter is string and "captura")
        {
            ViewModel.PrepararParaCaptura();
            return;
        }
#endif
        await ViewModel.CarregarAsync();
    }

    private async void AoTentarDeNovo(object sender, RoutedEventArgs e) => await ViewModel.CarregarAsync();

    private async void AoRestaurar(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is ItemDaQuarentena linha)
        {
            await ViewModel.RestaurarAsync(linha);
        }
    }

    /// <summary>Exige marcar "Entendi que não dá para desfazer". Cancelar é o botão padrão (Enter aciona Cancelar).</summary>
    private async void AoApagar(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not ItemDaQuarentena linha)
        {
            return;
        }

        var entendi = new CheckBox { Content = "Entendi que não dá para desfazer" };
        var dialogo = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Apagar definitivamente?",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = $"{linha.Programa}\n{linha.Descricao}\n\nO item será apagado da quarentena e não poderá ser restaurado.", TextWrapping = TextWrapping.Wrap },
                    entendi,
                },
            },
            PrimaryButtonText = "Apagar definitivamente",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            IsPrimaryButtonEnabled = false,
        };
        entendi.Checked += (_, _) => dialogo.IsPrimaryButtonEnabled = true;
        entendi.Unchecked += (_, _) => dialogo.IsPrimaryButtonEnabled = false;

        if (await dialogo.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ApagarAsync(linha);
        }
    }
}
