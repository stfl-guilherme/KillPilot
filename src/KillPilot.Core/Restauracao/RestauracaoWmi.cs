using System.Management;
using Microsoft.Win32;

namespace KillPilot.Core.Restauracao;

/// <summary>Implementação real: WMI, classe SystemRestore (namespace root\default). Exige administrador.</summary>
public sealed class RestauracaoWmi : IRestauracaoDoSistema
{
    private const string ClasseWmi = @"\\.\root\default:SystemRestore";

    // APPLICATION_UNINSTALL (1) e BEGIN_SYSTEM_CHANGE (100): valores documentados do SRSetRestorePoint.
    private const uint TipoDesinstalacao = 1;
    private const uint InicioDeMudanca = 100;

    public IReadOnlyList<PontoExistente> Listar()
    {
        using var classe = new ManagementClass(ClasseWmi);
        var pontos = new List<PontoExistente>();
        foreach (ManagementObject obj in classe.GetInstances())
        {
            using (obj)
            {
                var sequencia = Convert.ToUInt32(obj["SequenceNumber"]);
                var criado = ManagementDateTimeConverter.ToDateTime((string)obj["CreationTime"]);
                pontos.Add(new PontoExistente(sequencia, criado, (string?)obj["Description"] ?? string.Empty));
            }
        }

        return pontos;
    }

    public uint Criar(string descricao)
    {
        using var classe = new ManagementClass(ClasseWmi);
        var retorno = classe.InvokeMethod("CreateRestorePoint", [descricao, TipoDesinstalacao, InicioDeMudanca]);
        return Convert.ToUInt32(retorno);
    }

    public TimeSpan LimiteDeFrequencia()
    {
        // Só lê. O app nunca grava este valor. Sem o valor, o padrão do Windows é 1440 minutos (24 h).
        using var chave = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore");
        var minutos = chave?.GetValue("SystemRestorePointCreationFrequency") is int m && m >= 0 ? m : 1440;
        return TimeSpan.FromMinutes(minutos);
    }
}
