using KillPilot.App.ViewModels;
using KillPilot.Core.Programas;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace KillPilot.App.Views;

/// <summary>O que a tela de resíduos recebe ao abrir.</summary>
public sealed record ResiduosArgs(ProgramaInstalado Programa, IReadOnlyList<ProgramaInstalado> Todos);

public sealed partial class ResiduosPage : Page
{
    public ResiduosViewModel ViewModel { get; } = new();

    public ResiduosPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Disabled;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is ResiduosArgs args)
        {
            await ViewModel.CarregarAsync(args.Programa, args.Todos);
        }
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        ViewModel.Cancelar();
        base.OnNavigatedFrom(e);
    }

    private void AoVoltar(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }
}
