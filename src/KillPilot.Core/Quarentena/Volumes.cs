using System.Runtime.InteropServices;
using System.Text;

namespace KillPilot.Core.Quarentena;

/// <summary>
/// Identifica um disco pelo ID do volume (<c>\\?\Volume{GUID}\</c>) e não pela letra: a letra de um
/// pendrive muda, o ID não.
/// </summary>
public static class Volumes
{
    [DllImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeNameForVolumeMountPoint(string pontoDeMontagem, StringBuilder nomeDoVolume, uint tamanho);

    /// <summary>Raiz do disco do caminho (ex.: <c>C:\</c>), ou <c>null</c> se não for um caminho com letra de unidade.</summary>
    public static string? RaizDoCaminho(string caminho)
    {
        var raiz = Path.GetPathRoot(Path.GetFullPath(caminho));
        return string.IsNullOrEmpty(raiz) || raiz.StartsWith(@"\\", StringComparison.Ordinal) ? null : raiz;
    }

    /// <summary>ID estável do volume em que o caminho está, ou <c>null</c> se não der para descobrir.</summary>
    public static string? IdDoVolume(string caminho)
    {
        var raiz = RaizDoCaminho(caminho);
        return raiz is null ? null : IdDaRaiz(raiz);
    }

    /// <summary>A raiz atual (letra) do volume com esse ID, ou <c>null</c> se o disco não está disponível.</summary>
    public static string? RaizDoVolume(string id)
    {
        foreach (var unidade in DriveInfo.GetDrives())
        {
            try
            {
                if (unidade.IsReady && string.Equals(IdDaRaiz(unidade.RootDirectory.FullName), id, StringComparison.OrdinalIgnoreCase))
                {
                    return unidade.RootDirectory.FullName;
                }
            }
            catch (IOException)
            {
                // Unidade sumiu durante a consulta: ignora.
            }
        }

        return null;
    }

    private static string? IdDaRaiz(string raiz)
    {
        var buffer = new StringBuilder(64);
        return GetVolumeNameForVolumeMountPoint(raiz, buffer, (uint)buffer.Capacity) ? buffer.ToString() : null;
    }
}
