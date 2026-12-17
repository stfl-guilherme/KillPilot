using System.Text.RegularExpressions;
using KillPilot.Core.Programas;

namespace KillPilot.Core.Desinstalacao;

/// <summary>Um programa a executar: o arquivo e a linha de argumentos (já como texto).</summary>
public sealed record ComandoProcesso(string Executavel, string Argumentos);

/// <summary>
/// Monta o comando do desinstalador OFICIAL do programa (o <c>UninstallString</c> que o próprio programa
/// registrou). O KillPilot nunca desinstala por conta própria: ele só roda o que o programa declarou.
/// </summary>
public static partial class ComandoDeDesinstalacao
{
    /// <summary>
    /// Monta o comando. Para o uso normal (interface) <paramref name="silencioso"/> é false e roda o
    /// <c>UninstallString</c> como o programa registrou, só trocando o "/I" do MSI (modificar) por "/X" (remover).
    /// Devolve null se não houver comando utilizável (ou, no modo silencioso, se o programa não declarou como).
    /// </summary>
    public static ComandoProcesso? Montar(ProgramaInstalado programa, bool silencioso)
    {
        var texto = silencioso
            ? programa.ComandoDesinstalarSilencioso ?? DerivarSilencioso(programa.ComandoDesinstalar)
            : programa.ComandoDesinstalar;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var comando = Separar(Environment.ExpandEnvironmentVariables(texto.Trim()));
        if (comando is null)
        {
            return null;
        }

        return EhMsiexec(comando.Executavel) ? comando with { Argumentos = NormalizarMsi(comando.Argumentos, silencioso) } : comando;
    }

    /// <summary>Separa "exe" e "argumentos": com aspas, ou até o primeiro ".exe" (caminhos com espaço sem aspas).</summary>
    public static ComandoProcesso? Separar(string comando)
    {
        var texto = comando.Trim();
        if (texto.Length == 0)
        {
            return null;
        }

        if (texto[0] == '"')
        {
            var fim = texto.IndexOf('"', 1);
            if (fim < 2)
            {
                return null;
            }

            return new ComandoProcesso(texto[1..fim], texto[(fim + 1)..].Trim());
        }

        var i = texto.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (i < 0)
        {
            return null;
        }

        return new ComandoProcesso(texto[..(i + 4)], texto[(i + 4)..].Trim());
    }

    /// <summary>Só o MSI sabe ser silencioso sem o programa dizer como: /X{GUID} /qn /norestart.</summary>
    private static string? DerivarSilencioso(string? comando) =>
        comando is not null && comando.Contains("msiexec", StringComparison.OrdinalIgnoreCase) ? comando : null;

    private static bool EhMsiexec(string executavel) =>
        string.Equals(Path.GetFileName(executavel), "msiexec.exe", StringComparison.OrdinalIgnoreCase);

    private static string NormalizarMsi(string argumentos, bool silencioso)
    {
        // "/I{GUID}" abre o instalador em modo "modificar"; para desinstalar é "/X{GUID}".
        var resultado = TrocarI().Replace(argumentos, "/X");
        if (silencioso && !resultado.Contains("/qn", StringComparison.OrdinalIgnoreCase)
            && !resultado.Contains("/quiet", StringComparison.OrdinalIgnoreCase))
        {
            resultado += " /qn /norestart";
        }

        return resultado.Trim();
    }

    [GeneratedRegex(@"/I(?=\s*\{)", RegexOptions.IgnoreCase)]
    private static partial Regex TrocarI();
}
