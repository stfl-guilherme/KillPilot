namespace KillPilot.Core.Programas;

/// <summary>
/// Transforma os valores de uma chave Uninstall em um <see cref="ProgramaInstalado"/>.
/// Não toca no registro: recebe uma função que lê um valor pelo nome. Assim dá para testar.
/// </summary>
public static class InterpretadorEntrada
{
    private static readonly string[] TiposDeAtualizacao =
    [
        "Update", "Hotfix", "Security Update", "Update Rollup", "Service Pack",
    ];

    /// <returns>O programa, ou <c>null</c> se a entrada deve ficar escondida (ver docs/PROGRAMAS.md).</returns>
    public static ProgramaInstalado? Interpretar(
        string nomeChave,
        string caminhoChave,
        OrigemRegistro origem,
        Func<string, object?> lerValor)
    {
        var nome = Texto(lerValor("DisplayName"));
        var desinstalar = Texto(lerValor("UninstallString"));
        if (nome is null || desinstalar is null)
        {
            return null;
        }

        if (Inteiro(lerValor("SystemComponent")) == 1)
        {
            return null;
        }

        if (Texto(lerValor("ParentKeyName")) is not null)
        {
            return null;
        }

        var tipo = Texto(lerValor("ReleaseType"));
        if (tipo is not null && TiposDeAtualizacao.Contains(tipo, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        // EstimatedSize é gravado em KB.
        var kb = Inteiro(lerValor("EstimatedSize"));
        long? bytes = kb is > 0 ? kb.Value * 1024 : null;

        return new ProgramaInstalado(
            NomeChave: nomeChave,
            Nome: nome,
            Editor: Texto(lerValor("Publisher")),
            Versao: Texto(lerValor("DisplayVersion")),
            DataInstalacao: Texto(lerValor("InstallDate")),
            TamanhoEstimadoBytes: bytes,
            LocalInstalacao: Texto(lerValor("InstallLocation")),
            ComandoDesinstalar: desinstalar,
            ComandoDesinstalarSilencioso: Texto(lerValor("QuietUninstallString")),
            IconeExibicao: Texto(lerValor("DisplayIcon")),
            Origem: origem,
            CaminhoChave: caminhoChave);
    }

    private static string? Texto(object? valor)
    {
        var texto = valor?.ToString()?.Trim();
        return string.IsNullOrEmpty(texto) ? null : texto;
    }

    private static long? Inteiro(object? valor) => valor switch
    {
        int i => i,
        long l => l,
        // Alguns instaladores gravam números como texto.
        string s when long.TryParse(s, out var n) => n,
        _ => null,
    };
}
