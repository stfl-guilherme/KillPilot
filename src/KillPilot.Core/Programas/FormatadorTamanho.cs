using System.Globalization;

namespace KillPilot.Core.Programas;

/// <summary>Formata tamanhos em português: "12,4 GB", "846 MB", "—".</summary>
public static class FormatadorTamanho
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly string[] Unidades = ["B", "KB", "MB", "GB", "TB"];

    public static string Formatar(long? bytes)
    {
        if (bytes is null or < 0)
        {
            return "—";
        }

        double valor = bytes.Value;
        var unidade = 0;
        while (valor >= 1024 && unidade < Unidades.Length - 1)
        {
            valor /= 1024;
            unidade++;
        }

        // 3 algarismos significativos, sem zeros à direita: 3,41 · 41,8 · 846 · 5,9.
        var casas = unidade == 0 ? 0 : valor >= 100 ? 0 : valor >= 10 ? 1 : 2;
        var texto = valor.ToString("0." + new string('#', casas), PtBr);
        return $"{texto} {Unidades[unidade]}";
    }
}
