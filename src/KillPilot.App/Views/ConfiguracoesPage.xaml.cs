using KillPilot.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KillPilot.App.Views;

public sealed partial class ConfiguracoesPage : Page
{
    private bool _revertendo;

    public ConfiguracoesViewModel ViewModel { get; } = new();

    public ConfiguracoesPage()
    {
        InitializeComponent();
    }

    /// <summary>IsOn = simulação ligada. Ligar é livre. Desligar exige ação explícita: diálogo com Cancelar como padrão.</summary>
    private async void AoAlternarSimulacao(object sender, RoutedEventArgs e)
    {
        if (_revertendo || InterruptorSimulacao.IsOn == ViewModel.Simulacao)
        {
            return;
        }

        if (InterruptorSimulacao.IsOn)
        {
            ViewModel.DefinirSimulacao(true);
            return;
        }

        var dialogo = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Desligar o modo simulação?",
            Content = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = "Com a simulação desligada, o KillPilot passa a desinstalar programas e mover resíduos de verdade (para a quarentena, com restauração). "
                     + "Recomendamos testar primeiro em simulação.",
            },
            PrimaryButtonText = "Desligar a simulação",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialogo.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.DefinirSimulacao(false);
            return;
        }

        _revertendo = true;
        InterruptorSimulacao.IsOn = true;
        _revertendo = false;
    }
}
