using Microsoft.Win32;

namespace KillPilot.Core.Seguranca;

/// <summary>
/// Detecta o Windows Sandbox por DOIS sinais juntos (os dois precisam bater):
/// 1) o usuário atual é WDAGUtilityAccount (no host ela existe, mas desabilitada); e
/// 2) o firmware é de máquina virtual da Microsoft ("Microsoft Corporation" / "Virtual Machine").
/// Qualquer dúvida devolve false (lado seguro).
/// </summary>
public static class DeteccaoDeSandbox
{
    public static bool EstaNoSandbox() =>
        string.Equals(Environment.UserName, "WDAGUtilityAccount", StringComparison.OrdinalIgnoreCase)
        && string.Equals(LerBios("SystemManufacturer"), "Microsoft Corporation", StringComparison.OrdinalIgnoreCase)
        && string.Equals(LerBios("SystemProductName"), "Virtual Machine", StringComparison.OrdinalIgnoreCase);

    public static string Descricao() =>
        $"usuário={Environment.UserName}; firmware={LerBios("SystemManufacturer")}/{LerBios("SystemProductName")}; sandbox={EstaNoSandbox()}";

    private static string? LerBios(string nome)
    {
        using var chave = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return chave?.GetValue(nome) as string;
    }
}
