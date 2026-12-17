using KillPilot.Core.Restauracao;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KillPilot.App.Views;

/// <summary>
/// Os diálogos de falha do ponto de restauração. Cancelar é o botão Close e o padrão (DefaultButton = Close):
/// Enter aciona Cancelar, nunca "Continuar sem ponto".
/// </summary>
internal static class DialogoDoPonto
{
    public static ContentDialog Criar(XamlRoot raiz, ResultadoPonto ponto)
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
        return new ContentDialog
        {
            XamlRoot = raiz,
            Title = titulo,
            Content = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Continuar sem ponto",
            CloseButtonText = "Cancelar",
            RequestedTheme = (raiz.Content as FrameworkElement)?.RequestedTheme ?? ElementTheme.Default,
            DefaultButton = ContentDialogButton.Close,
        };
    }

    /// <summary>True só se o usuário clicou em "Continuar sem ponto".</summary>
    public static async Task<bool> PerguntarAsync(XamlRoot raiz, ResultadoPonto ponto) =>
        await Criar(raiz, ponto).ShowAsync() == ContentDialogResult.Primary;
}
