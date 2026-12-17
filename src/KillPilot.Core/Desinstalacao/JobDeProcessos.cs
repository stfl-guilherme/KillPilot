using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KillPilot.Core.Desinstalacao;

/// <summary>
/// Job Object do Windows: junta o desinstalador e TODOS os processos que ele disparar (NSIS se copia para Temp,
/// Squirrel lança outro processo). Dá para esperar o fim da árvore inteira, não só do primeiro processo.
/// </summary>
internal sealed class JobDeProcessos : IDisposable
{
    private const int InformacaoBasicaDeContabilidade = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct ContabilidadeBasica
    {
        public long TotalUserTime;
        public long TotalKernelTime;
        public long ThisPeriodTotalUserTime;
        public long ThisPeriodTotalKernelTime;
        public uint TotalPageFaultCount;
        public uint TotalProcesses;
        public uint ActiveProcesses;
        public uint TotalTerminatedProcesses;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObjectW(IntPtr atributos, string? nome);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processo);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int classe, out ContabilidadeBasica info, int tamanho, IntPtr retorno);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(IntPtr job, uint codigo);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    private IntPtr _job;

    public JobDeProcessos()
    {
        _job = CreateJobObjectW(IntPtr.Zero, null);
        if (_job == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    /// <summary>False se não deu para colocar o processo no job (aí só o processo principal é esperado).</summary>
    public bool Adicionar(Process processo)
    {
        try
        {
            return AssignProcessToJobObject(_job, processo.Handle);
        }
        catch (InvalidOperationException)
        {
            return false; // o processo já terminou
        }
    }

    /// <summary>Quantos processos do job ainda estão vivos (0 = a árvore inteira terminou).</summary>
    public uint Ativos() =>
        QueryInformationJobObject(_job, InformacaoBasicaDeContabilidade, out var info, Marshal.SizeOf<ContabilidadeBasica>(), IntPtr.Zero)
            ? info.ActiveProcesses
            : 0;

    public void Encerrar()
    {
        if (_job != IntPtr.Zero)
        {
            TerminateJobObject(_job, 1);
        }
    }

    public void Dispose()
    {
        if (_job != IntPtr.Zero)
        {
            CloseHandle(_job);
            _job = IntPtr.Zero;
        }
    }
}
