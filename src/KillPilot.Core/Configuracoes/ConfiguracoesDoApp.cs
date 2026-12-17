using System.Text.Json;

namespace KillPilot.Core.Configuracoes;

public enum TemaDoApp
{
    Sistema,
    Claro,
    Escuro,
}

/// <summary>
/// Configurações do app, guardadas em %ProgramData%\KillPilot\configuracoes.json.
/// Segurança: o modo simulação começa LIGADO e qualquer valor ilegível, ausente ou corrompido volta ao
/// padrão seguro (simulação ligada, ponto de restauração ligado). Só desliga com ação explícita em Configurações.
/// </summary>
public sealed class ConfiguracoesDoApp
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>%ProgramData%\KillPilot\configuracoes.json</summary>
    public static string ArquivoPadrao { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KillPilot", "configuracoes.json");

    public bool Simulacao { get; set; } = true;

    public bool CriarPontoDeRestauracao { get; set; } = true;

    public TemaDoApp Tema { get; set; } = TemaDoApp.Sistema;

    /// <summary>Lê o arquivo; se não existe ou está ilegível, devolve os padrões seguros.</summary>
    public static ConfiguracoesDoApp Carregar(string arquivo)
    {
        try
        {
            if (File.Exists(arquivo))
            {
                var lidas = JsonSerializer.Deserialize<ConfiguracoesDoApp>(File.ReadAllText(arquivo), Json);
                if (lidas is not null && Enum.IsDefined(lidas.Tema))
                {
                    return lidas;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // cai no padrão seguro
        }

        return new ConfiguracoesDoApp();
    }

    /// <summary>Grava de forma atômica (arquivo temporário e troca).</summary>
    public void Salvar(string arquivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        var temporario = arquivo + ".tmp";
        File.WriteAllText(temporario, JsonSerializer.Serialize(this, Json));
        File.Move(temporario, arquivo, overwrite: true);
    }
}
