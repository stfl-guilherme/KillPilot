using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KillPilot.Core.Desinstalacao;

/// <summary>
/// Job Object do Windows: junta o desinstalador e TODOS os processos que ele disparar (NSIS se copia para Temp,
/// Squirrel lança outro). Dá para esperar a árvore inteira. Sem limites: nunca encerra nada
/// (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE desligado) e não expõe "terminar job".
/// </summary>
internal sealed class JobDeProcessos : IDisposable
{
    private const int ListaDeIdsDoJob = 3;            // JobObjectBasicProcessIdList
    private const int LimitesEstendidos = 9;          // JobObjectExtendedLimitInformation
    private const int MaximoDeIds = 256;

    [StructLayout(LayoutKind.Sequential)]
    private struct LimiteBasico
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ContadoresDeIo
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LimiteEstendido
    {
        public LimiteBasico Basico;
        public ContadoresDeIo Io;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObjectW(IntPtr atributos, string? nome);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processo);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int classe, IntPtr info, int tamanho, IntPtr retorno);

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

    /// <summary>False se não deu para colocar o processo no job (aí só o processo principal é acompanhado).</summary>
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

    /// <summary>IDs dos processos que ainda estão vivos no job (vazio = a árvore inteira terminou).</summary>
    public IReadOnlyList<int> IdsAtivos()
    {
        // Estrutura: DWORD total, DWORD naLista, ULONG_PTR[] ids.
        var tamanho = 8 + (IntPtr.Size * MaximoDeIds);
        var buffer = Marshal.AllocHGlobal(tamanho);
        try
        {
            if (!QueryInformationJobObject(_job, ListaDeIdsDoJob, buffer, tamanho, IntPtr.Zero))
            {
                return [];
            }

            var naLista = Marshal.ReadInt32(buffer, 4);
            var ids = new List<int>(naLista);
            for (var i = 0; i < naLista && i < MaximoDeIds; i++)
            {
                ids.Add((int)Marshal.ReadIntPtr(buffer, 8 + (i * IntPtr.Size)));
            }

            return ids;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>LimitFlags do job. Deve ser 0: nada de KILL_ON_JOB_CLOSE (0x2000).</summary>
    public uint FlagsDeLimite()
    {
        var tamanho = Marshal.SizeOf<LimiteEstendido>();
        var buffer = Marshal.AllocHGlobal(tamanho);
        try
        {
            return QueryInformationJobObject(_job, LimitesEstendidos, buffer, tamanho, IntPtr.Zero)
                ? Marshal.PtrToStructure<LimiteEstendido>(buffer).Basico.LimitFlags
                : uint.MaxValue;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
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
