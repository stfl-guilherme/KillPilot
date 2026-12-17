using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KillPilot.Core.Residuos;

/// <summary>Normaliza nomes de programas, editores e pastas para poder compará-los.</summary>
public static partial class Normalizador
{
    private static readonly HashSet<string> TokensDeArquitetura = new(StringComparer.Ordinal)
    {
        "x64", "x86", "amd64", "arm64", "64bit", "32bit", "bit",
    };

    private static readonly HashSet<string> SufixosCorporativos = new(StringComparer.Ordinal)
    {
        "inc", "llc", "ltd", "limited", "corp", "corporation", "co", "gmbh", "sa", "ag", "foundation", "team", "project", "the",
    };

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")]
    private static partial Regex EntreParenteses();

    [GeneratedRegex(@"^\{?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}?$")]
    private static partial Regex Guid();

    public static bool PareceGuid(string? texto) => texto is not null && Guid().IsMatch(texto.Trim());

    /// <summary>Palavras do nome, sem acentos, sem arquitetura e sem versão. Ex.: "7-Zip 24.08 (x64)" → ["7", "zip"].</summary>
    public static IReadOnlyList<string> TokensDoNome(string? texto)
    {
        var palavras = Palavras(texto);
        var resultado = new List<string>();
        for (var i = 0; i < palavras.Count; i++)
        {
            var p = palavras[i];
            if (TokensDeArquitetura.Contains(p))
            {
                continue;
            }

            // Número solto depois da primeira palavra é versão ("24", "08", "2026"), não nome.
            if (i > 0 && p.All(char.IsDigit))
            {
                continue;
            }

            resultado.Add(p);
        }

        return resultado;
    }

    /// <summary>Como <see cref="TokensDoNome"/>, mas também descarta "Inc", "Corporation" etc.</summary>
    public static IReadOnlyList<string> TokensDoEditor(string? texto) =>
        TokensDoNome(texto).Where(t => !SufixosCorporativos.Contains(t)).ToArray();

    /// <summary>Forma compacta (só letras, dígitos e '+'), para comparação: "7zip", "notepad++".</summary>
    public static string Compacto(IEnumerable<string> tokens) => string.Concat(tokens);

    private static List<string> Palavras(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return [];
        }

        var semParenteses = EntreParenteses().Replace(texto, " ");
        var decomposto = semParenteses.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var minuscula = char.ToLowerInvariant(c);
            sb.Append(minuscula is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '+' ? minuscula : ' ');
        }

        return [.. sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }
}
