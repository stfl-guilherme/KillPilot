using KillPilot.Core.Desinstalacao;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KillPilot.App.Views;

/// <summary>
/// O desinstalador passou do tempo-limite. Mostra os processos que ainda estão no job e pergunta. O KillPilot NUNCA encerra
/// esses processos. "Parar de esperar" é o botão padrão e encerra o fluxo sem varrer resíduos.
/// </summary>
internal static class DialogoDeEspera
{
    public static ContentDialog Criar(XamlRoot raiz, IReadOnlyList<ProcessoNoJob> processos)
    {
        var lista = processos.Count == 0
            ? "(nenhum processo restante)"
            : string.Join("\n", processos.Select(p => $"• {p.Nome}" + (p.Caminho is null ? string.Empty : $"  ({p.Caminho})")));
        return new ContentDialog
        {
            XamlRoot = raiz,
            Title = "O desinstalador ainda está trabalhando",
            Content = new ScrollViewer
            {
                MaxHeight = 320,
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = "Já passou do tempo esperado e estes processos continuam rodando:\n\n" + lista
                         + "\n\nO KillPilot não encerra nenhum deles. \"Parar de esperar\" encerra esta desinstalação sem procurar resíduos.",
                },
            },
            PrimaryButtonText = "Esperar mais",
            CloseButtonText = "Parar de esperar",
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = (raiz.Content as FrameworkElement)?.RequestedTheme ?? ElementTheme.Default,
        };
    }

    /// <summary>True só se o usuário clicou em "Esperar mais".</summary>
    public static async Task<bool> PerguntarAsync(XamlRoot raiz, IReadOnlyList<ProcessoNoJob> processos) =>
        await Criar(raiz, processos).ShowAsync() == ContentDialogResult.Primary;
}
