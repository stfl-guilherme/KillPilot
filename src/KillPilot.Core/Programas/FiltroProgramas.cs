namespace KillPilot.Core.Programas;

public enum FiltroProgramas
{
    Todos,
    Grandes,
    Recentes,
}

/// <summary>Regras dos filtros e da busca da lista de programas (ver docs/PROGRAMAS.md).</summary>
public static class RegrasDeLista
{
    /// <summary>"Grandes": 500 MB ou mais.</summary>
    public const long LimiteGrandesBytes = 500L * 1024 * 1024;

    /// <summary>"Recentes": instalados nos últimos 30 dias.</summary>
    public const int DiasRecentes = 30;

    /// <param name="tamanhoBytes">Tamanho conhecido; <c>null</c> (mostrado como "—") nunca entra em "Grandes".</param>
    /// <param name="dataInstalacao">Sem data válida, o programa nunca entra em "Recentes".</param>
    public static bool Corresponde(FiltroProgramas filtro, long? tamanhoBytes, DateOnly? dataInstalacao, DateOnly hoje) =>
        filtro switch
        {
            FiltroProgramas.Todos => true,
            FiltroProgramas.Grandes => tamanhoBytes is { } t && t >= LimiteGrandesBytes,
            FiltroProgramas.Recentes => dataInstalacao is { } d
                && d <= hoje
                && d >= hoje.AddDays(-DiasRecentes),
            _ => throw new ArgumentOutOfRangeException(nameof(filtro)),
        };

    /// <summary>Busca por nome ou editor, sem diferenciar maiúsculas nem acentos.</summary>
    public static bool CorrespondeBusca(string? busca, string nome, string? editor)
    {
        if (string.IsNullOrWhiteSpace(busca))
        {
            return true;
        }

        var termo = busca.Trim();
        return Contem(nome, termo) || (editor is not null && Contem(editor, termo));
    }

    private static bool Contem(string texto, string termo) =>
        System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
            texto,
            termo,
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
}
