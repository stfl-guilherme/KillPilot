namespace KillPilot.Core.Residuos;

/// <summary>Utilidades para ler comandos gravados no registro (Run, App Paths, DisplayIcon).</summary>
public static class Comandos
{
    /// <summary>
    /// Extrai o caminho do executável de um comando. Aceita aspas, argumentos, "arquivo.exe,0" (ícone)
    /// e caminhos com espaços sem aspas. Devolve <c>null</c> se não achar um .exe.
    /// </summary>
    public static string? ExtrairExecutavel(string? comando)
    {
        if (string.IsNullOrWhiteSpace(comando))
        {
            return null;
        }

        var texto = comando.Trim();
        if (texto.StartsWith('"'))
        {
            var fim = texto.IndexOf('"', 1);
            texto = fim > 1 ? texto[1..fim] : texto[1..];
        }

        var indice = texto.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (indice < 0)
        {
            return null;
        }

        var caminho = texto[..(indice + 4)].Trim();
        return caminho.Length > 4 ? caminho : null;
    }

    /// <summary>True se <paramref name="caminho"/> está estritamente dentro de <paramref name="pasta"/>.</summary>
    public static bool EstaDentro(string? caminho, string? pasta)
    {
        if (string.IsNullOrWhiteSpace(caminho) || string.IsNullOrWhiteSpace(pasta))
        {
            return false;
        }

        try
        {
            var c = Path.GetFullPath(caminho);
            var p = Path.GetFullPath(pasta).TrimEnd('\\') + @"\";
            return c.Length > p.Length && c.StartsWith(p, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
