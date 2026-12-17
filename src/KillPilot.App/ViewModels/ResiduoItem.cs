using KillPilot.Core.Programas;
using KillPilot.Core.Residuos;
using Microsoft.UI.Xaml;

namespace KillPilot.App.ViewModels;

/// <summary>Uma linha da lista de resíduos, pronta para mostrar.</summary>
public sealed class ResiduoItem(Residuo residuo)
{
    public Residuo Residuo { get; } = residuo;

    public string Caminho => Residuo.Caminho;

    public string Detalhe
    {
        get
        {
            var partes = new List<string> { Residuo.Motivo, $"regra {Residuo.Regra}" };
            if (Residuo.TamanhoBytes is not null)
            {
                partes.Add(FormatadorTamanho.Formatar(Residuo.TamanhoBytes));
            }

            return string.Join(" · ", partes);
        }
    }

    public string TextoSelo => Residuo.Selo switch
    {
        SeloResiduo.Seguro => "Seguro",
        SeloResiduo.Provavel => "Provável",
        _ => "Verificar",
    };

    public Visibility EhSeguro => Residuo.Selo == SeloResiduo.Seguro ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EhProvavel => Residuo.Selo == SeloResiduo.Provavel ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EhVerificar => Residuo.Selo == SeloResiduo.Verificar ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Nome da caixa de seleção para o leitor de tela: selo + caminho.</summary>
    public string NomeAcessivel => $"{TextoSelo}: {Caminho}";

    /// <summary>Nome lido pelo leitor de tela.</summary>
    public override string ToString() => $"{TextoSelo}: {Caminho}";
}
