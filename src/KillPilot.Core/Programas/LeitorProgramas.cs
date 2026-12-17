using Microsoft.Win32;

namespace KillPilot.Core.Programas;

/// <summary>Lê as chaves Uninstall do registro (HKLM 64, HKLM 32 e HKCU).</summary>
public sealed class LeitorProgramas
{
    private const string CaminhoUninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public IReadOnlyList<ProgramaInstalado> Listar()
    {
        var resultado = new List<ProgramaInstalado>();
        LerOrigem(RegistryHive.LocalMachine, RegistryView.Registry64, OrigemRegistro.MaquinaPrograma64, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", resultado);
        LerOrigem(RegistryHive.LocalMachine, RegistryView.Registry32, OrigemRegistro.MaquinaPrograma32, @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", resultado);
        LerOrigem(RegistryHive.CurrentUser, RegistryView.Registry64, OrigemRegistro.Usuario, @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall", resultado);
        return resultado;
    }

    private static void LerOrigem(
        RegistryHive hive,
        RegistryView visao,
        OrigemRegistro origem,
        string caminhoExibicao,
        List<ProgramaInstalado> destino)
    {
        using var raiz = RegistryKey.OpenBaseKey(hive, visao);
        using var uninstall = raiz.OpenSubKey(CaminhoUninstall, writable: false);
        if (uninstall is null)
        {
            return;
        }

        foreach (var nomeSubchave in uninstall.GetSubKeyNames())
        {
            try
            {
                using var chave = uninstall.OpenSubKey(nomeSubchave, writable: false);
                if (chave is null)
                {
                    continue;
                }

                var programa = InterpretadorEntrada.Interpretar(
                    nomeSubchave,
                    $@"{caminhoExibicao}\{nomeSubchave}",
                    origem,
                    nomeValor => chave.GetValue(nomeValor));
                if (programa is not null)
                {
                    destino.Add(programa);
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Uma chave ilegível não deve derrubar a lista inteira.
            }
        }
    }
}
