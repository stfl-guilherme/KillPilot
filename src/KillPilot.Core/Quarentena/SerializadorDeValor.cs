using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;

namespace KillPilot.Core.Quarentena;

/// <summary>
/// Guarda e recria um valor de registro (nome, tipo e dado) sem depender de arquivo .reg, para
/// restaurar SÓ aquele valor sem tocar nos outros da chave.
/// </summary>
public static class SerializadorDeValor
{
    public static (string Tipo, string Dado)? Serializar(RegistryValueKind tipo, object? dado) => (tipo, dado) switch
    {
        (RegistryValueKind.String or RegistryValueKind.ExpandString, string s) => (tipo.ToString(), s),
        (RegistryValueKind.DWord, int i) => (tipo.ToString(), i.ToString(CultureInfo.InvariantCulture)),
        (RegistryValueKind.QWord, long l) => (tipo.ToString(), l.ToString(CultureInfo.InvariantCulture)),
        (RegistryValueKind.Binary, byte[] b) => (tipo.ToString(), Convert.ToBase64String(b)),
        (RegistryValueKind.MultiString, string[] m) => (tipo.ToString(), JsonSerializer.Serialize(m)),
        _ => null, // tipo que não sabemos restaurar fielmente: melhor não apagar
    };

    public static (RegistryValueKind Tipo, object Dado)? Desserializar(string? tipo, string? dado)
    {
        if (dado is null || !Enum.TryParse<RegistryValueKind>(tipo, out var kind))
        {
            return null;
        }

        try
        {
            return kind switch
            {
                RegistryValueKind.String or RegistryValueKind.ExpandString => (kind, dado),
                RegistryValueKind.DWord => (kind, int.Parse(dado, CultureInfo.InvariantCulture)),
                RegistryValueKind.QWord => (kind, long.Parse(dado, CultureInfo.InvariantCulture)),
                RegistryValueKind.Binary => (kind, Convert.FromBase64String(dado)),
                RegistryValueKind.MultiString => (kind, JsonSerializer.Deserialize<string[]>(dado) ?? []),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or JsonException)
        {
            return null;
        }
    }
}
