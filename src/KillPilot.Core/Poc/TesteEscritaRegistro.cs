using System.Diagnostics;
using Microsoft.Win32;

namespace KillPilot.Core.Poc;

/// <summary>Resultado de um passo da prova de conceito.</summary>
public sealed record PassoPoc(string Descricao, bool Esperado, bool Obtido, string? Detalhe = null)
{
    public bool Passou => Esperado == Obtido;
}

/// <summary>
/// SÓ PARA A PROVA DE CONCEITO DO MARCO 1 (será removida depois).
/// Confirma que criar e apagar chaves de registro afeta o registro REAL: sem
/// virtualização e sem cair em WOW6432Node. Mexe apenas em chaves chamadas
/// "KillPilotTeste". A regra "uma única classe destrutiva" vale para o app final.
/// </summary>
public static class TesteEscritaRegistro
{
    public const string NomeChave = "KillPilotTeste";

    public static IReadOnlyList<PassoPoc> Criar()
    {
        var passos = new List<PassoPoc>();
        foreach (var (hive, _) in Raizes())
        {
            using var raiz = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var chave = raiz.CreateSubKey($@"{CaminhoPai(hive)}\{NomeChave}");
            chave.SetValue("Valor", "criado pelo KillPilot (prova de conceito)");
        }

        passos.AddRange(Verificar(esperaExistir: true));
        return passos;
    }

    public static IReadOnlyList<PassoPoc> Apagar()
    {
        foreach (var (hive, _) in Raizes())
        {
            using var raiz = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            raiz.DeleteSubKeyTree($@"{CaminhoPai(hive)}\{NomeChave}", throwOnMissingSubKey: false);
        }

        return Verificar(esperaExistir: false);
    }

    /// <summary>
    /// Confere por três caminhos independentes. O reg.exe é um processo à parte
    /// (64 bits), então enxerga o registro real, não o que o nosso processo "acha".
    /// </summary>
    public static IReadOnlyList<PassoPoc> Verificar(bool esperaExistir)
    {
        var passos = new List<PassoPoc>();
        foreach (var (hive, nome) in Raizes())
        {
            var caminho = $@"{CaminhoPai(hive)}\{NomeChave}";

            using var r64 = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var c64 = r64.OpenSubKey(caminho);
            passos.Add(new PassoPoc($"{nome}: visão de 64 bits {(esperaExistir ? "tem" : "não tem")} a chave", esperaExistir, c64 is not null));

            var regExe = ExisteViaRegExe($@"{nome}\{caminho}");
            passos.Add(new PassoPoc($"{nome}: reg.exe (processo externo) {(esperaExistir ? "enxerga" : "não enxerga")} a chave", esperaExistir, regExe));
        }

        // Se a escrita tivesse caído na visão de 32 bits, a chave apareceria aqui.
        using var r32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var c32 = r32.OpenSubKey($@"SOFTWARE\{NomeChave}");
        passos.Add(new PassoPoc(@"HKLM: visão de 32 bits (WOW6432Node) NÃO tem a chave", false, c32 is not null));

        // Se a escrita tivesse sido virtualizada, iria para o VirtualStore do usuário.
        using var vs = Registry.CurrentUser.OpenSubKey($@"Software\Classes\VirtualStore\MACHINE\SOFTWARE\{NomeChave}");
        passos.Add(new PassoPoc("VirtualStore NÃO tem a chave (sem virtualização)", false, vs is not null));
        return passos;
    }

    private static IEnumerable<(RegistryHive Hive, string Nome)> Raizes()
    {
        yield return (RegistryHive.CurrentUser, "HKCU");
        yield return (RegistryHive.LocalMachine, "HKLM");
    }

    private static string CaminhoPai(RegistryHive hive) =>
        hive == RegistryHive.CurrentUser ? "Software" : "SOFTWARE";

    private static bool ExisteViaRegExe(string caminhoCompleto)
    {
        var regExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "reg.exe");
        var info = new ProcessStartInfo(regExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("query");
        info.ArgumentList.Add(caminhoCompleto);
        info.ArgumentList.Add("/reg:64");

        using var processo = Process.Start(info) ?? throw new InvalidOperationException("Não foi possível iniciar o reg.exe.");
        processo.StandardOutput.ReadToEnd();
        processo.StandardError.ReadToEnd();
        processo.WaitForExit();
        return processo.ExitCode == 0;
    }
}
