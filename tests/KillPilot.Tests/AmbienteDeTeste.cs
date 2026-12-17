using System.Security.Principal;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>
/// Onde a suíte está rodando. Serve para uma proteção extra: os testes que usam o executor REAL
/// (que de fato move/apaga) não rodam com administrador fora do Windows Sandbox.
/// </summary>
internal static class AmbienteDeTeste
{
    public const string MensagemElevadoForaDoSandbox = "elevado fora do Sandbox";

    public static bool EstaElevado()
    {
        using var identidade = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// Detecta o Windows Sandbox por DOIS sinais juntos (os dois precisam bater):
    /// 1) o usuário atual é WDAGUtilityAccount (a conta que o Sandbox usa; no host ela existe, mas
    ///    desabilitada, então só vale como "usuário atual"); e
    /// 2) o firmware é de máquina virtual da Microsoft (SystemManufacturer "Microsoft Corporation" e
    ///    SystemProductName "Virtual Machine"), porque o Sandbox roda sobre o Hyper-V.
    /// Se algum sinal falhar, devolve false: o erro cai para o lado seguro (a suíte pula os testes reais).
    /// </summary>
    public static bool EstaNoSandbox()
    {
        var usuario = string.Equals(Environment.UserName, "WDAGUtilityAccount", StringComparison.OrdinalIgnoreCase);
        return usuario && FirmwareEhMaquinaVirtualDaMicrosoft();
    }

    public static string Descricao() =>
        $"usuário={Environment.UserName}; firmware={Fabricante()}/{Produto()}; elevado={EstaElevado()}; sandbox={EstaNoSandbox()}";

    /// <summary>Pula o teste atual se estiver elevado fora do Sandbox. Chamar ANTES de qualquer ação.</summary>
    public static void PularSeElevadoForaDoSandbox() =>
        Assert.SkipWhen(EstaElevado() && !EstaNoSandbox(), MensagemElevadoForaDoSandbox);

    private static bool FirmwareEhMaquinaVirtualDaMicrosoft() =>
        string.Equals(Fabricante(), "Microsoft Corporation", StringComparison.OrdinalIgnoreCase)
        && string.Equals(Produto(), "Virtual Machine", StringComparison.OrdinalIgnoreCase);

    private static string? Fabricante() => LerBios("SystemManufacturer");

    private static string? Produto() => LerBios("SystemProductName");

    private static string? LerBios(string nome)
    {
        using var chave = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return chave?.GetValue(nome) as string;
    }
}
