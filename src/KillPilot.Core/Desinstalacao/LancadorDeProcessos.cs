using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KillPilot.Core.Desinstalacao;

/// <summary>Um processo que ainda está no job do desinstalador.</summary>
public sealed record ProcessoNoJob(int Id, string Nome, string? Caminho);

/// <summary>Um processo lançado (o desinstalador) e a árvore que ele dispara.</summary>
public interface IProcessoLancado : IDisposable
{
    /// <summary>O processo PRINCIPAL já terminou?</summary>
    bool Terminou { get; }

    int? CodigoDeSaida { get; }

    /// <summary>Todos os processos vivos da árvore (inclui o principal enquanto vive).</summary>
    IReadOnlyList<ProcessoNoJob> ProcessosAtivos();
}

/// <summary>
/// A ÚNICA porta pela qual o app lança processos de desinstalação. Existe como interface para os testes provarem,
/// com um lançador falso, que nada é lançado em simulação nem com a trava ativa.
/// </summary>
public interface ILancadorDeProcessos
{
    /// <exception cref="Win32Exception">O processo não pôde ser iniciado.</exception>
    IProcessoLancado Iniciar(string executavel, string argumentos);
}

/// <summary>
/// Lançador real: o processo entra num Job Object. O job NUNCA tem limites: em especial JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
/// fica DESLIGADO, então fechar o KillPilot não mata o desinstalador. O app nunca encerra os processos do job.
/// </summary>
internal sealed class LancadorReal : ILancadorDeProcessos
{
    public IProcessoLancado Iniciar(string executavel, string argumentos)
    {
        var job = new JobDeProcessos();
        try
        {
            var processo = Process.Start(new ProcessStartInfo(executavel, argumentos) { UseShellExecute = false })
                ?? throw new Win32Exception("O processo não iniciou.");
            var noJob = job.Adicionar(processo);
            return new ProcessoReal(processo, job, noJob);
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    internal sealed class ProcessoReal(Process processo, JobDeProcessos job, bool noJob) : IProcessoLancado
    {
        public bool Terminou => processo.HasExited;

        public int? CodigoDeSaida => processo.HasExited ? processo.ExitCode : null;

        /// <summary>Flags de limite do job (só para teste): 0 = sem limites, logo sem KILL_ON_JOB_CLOSE (0x2000).</summary>
        internal uint FlagsDeLimiteDoJob => job.FlagsDeLimite();

        public IReadOnlyList<ProcessoNoJob> ProcessosAtivos()
        {
            if (!noJob)
            {
                return processo.HasExited ? [] : [Descrever(processo.Id)];
            }

            return [.. job.IdsAtivos().Select(Descrever)];
        }

        private static ProcessoNoJob Descrever(int id)
        {
            try
            {
                using var p = Process.GetProcessById(id);
                string? caminho = null;
                try
                {
                    caminho = p.MainModule?.FileName;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    // sem acesso ao módulo principal
                }

                return new ProcessoNoJob(id, p.ProcessName, caminho);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return new ProcessoNoJob(id, "(já terminou)", null);
            }
        }

        public void Dispose()
        {
            job.Dispose(); // fechar o handle NÃO encerra nada: não há KILL_ON_JOB_CLOSE
            processo.Dispose();
        }
    }
}
