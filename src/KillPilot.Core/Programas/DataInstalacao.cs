using System.Globalization;

namespace KillPilot.Core.Programas;

/// <summary>Interpreta o valor InstallDate do registro (normalmente AAAAMMDD).</summary>
public static class DataInstalacao
{
    public static DateOnly? Interpretar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var texto = valor.Trim();
        string[] formatos = ["yyyyMMdd", "yyyy/MM/dd", "yyyy-MM-dd"];
        return DateOnly.TryParseExact(texto, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            ? data
            : null;
    }

    public static string Formatar(DateOnly? data) =>
        data is { } d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "—";
}
