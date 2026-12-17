using System.ComponentModel;
using System.Diagnostics;
using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;

namespace KillPilot.Core.Desinstalacao;

public enum SituacaoDoPrograma
{
    /// <summary>A entrada do programa sumiu da lista de instalados.</summary>
    Removido,

    /// <summary>A entrada continua lá (o desinstalador foi cancelado, falhou ou ainda está trabalhando).</summary>
    AindaInstalado,
}

public sealed record ResultadoDesinstalador(
    bool Iniciou,
    int? CodigoDeSaida,
    bool TempoEsgotado,
    SituacaoDoPrograma Situacao,
    string Mensagem,
    bool ExecutavelAindaExiste = false)
{
    public bool Removido => Situacao == SituacaoDoPrograma.Removido;

    /// <summary>
    /// Só procura resíduos se a desinstalação parece concluída: iniciou, não estourou o tempo e (a entrada sumiu OU o
    /// executável do programa sumiu). Chave Uninstall + executável ainda presentes = não concluída: nada é tocado.
    /// </summary>
    public bool PodeProcurarResiduos => Iniciou && !TempoEsgotado && (Removido || !ExecutavelAindaExiste);

    public const string AvisoNaoConcluida = "A desinstalação não parece ter sido concluída";
}

/// <summary>
/// Roda o desinstalador oficial do programa e ESPERA terminar. Não apaga nada por conta própria (rodar o
/// desinstalador do próprio programa não passa pela classe de operações destrutivas: é o programa que se remove).
/// </summary>
public sealed class DesinstaladorOficial(Func<IReadOnlyList<ProgramaInstalado>> listarInstalados, LogDeOperacoes log)
{
    /// <summary>Quanto esperar a entrada sumir depois que o processo terminou (alguns desinstaladores se relançam).</summary>
    public TimeSpan EsperaPelaRemocao { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Tempo máximo para a árvore inteira de processos terminar (usado quando <c>limite</c> não é informado).</summary>
    public TimeSpan LimitePadrao { get; init; } = TimeSpan.FromMinutes(30);

    public ResultadoDesinstalador Executar(ProgramaInstalado programa, bool silencioso, TimeSpan? limite, CancellationToken cancelamento = default)
    {
        var comando = ComandoDeDesinstalacao.Montar(programa, silencioso);
        if (comando is null)
        {
            return Falha($"O programa não declarou um comando de desinstalação{(silencioso ? " silencioso" : string.Empty)}.", programa);
        }

        var executavel = ResolverExecutavel(comando.Executavel);
        if (executavel is null)
        {
            return Falha($"O desinstalador não foi encontrado: {comando.Executavel}", programa);
        }

        log.Info($"Desinstalando \"{programa.Nome}\": {executavel} {comando.Argumentos}");
        int codigo;
        var espera = limite ?? LimitePadrao;
        try
        {
            var info = new ProcessStartInfo(executavel, comando.Argumentos) { UseShellExecute = false };
            using var job = new JobDeProcessos();
            using var processo = Process.Start(info) ?? throw new InvalidOperationException("O processo não iniciou.");
            var noJob = job.Adicionar(processo);
            using var registro = cancelamento.Register(() => { job.Encerrar(); TentarEncerrar(processo); });

            // Espera o processo E todos os que ele disparar (NSIS copia-se para Temp; Squirrel lança outro).
            var fim = DateTime.UtcNow + espera;
            while (true)
            {
                var terminou = processo.HasExited && (!noJob || job.Ativos() == 0);
                if (terminou || cancelamento.IsCancellationRequested)
                {
                    break;
                }

                if (DateTime.UtcNow >= fim)
                {
                    job.Encerrar();
                    TentarEncerrar(processo);
                    var aviso = $"O desinstalador de \"{programa.Nome}\" passou de {espera.TotalMinutes:0.#} minuto(s) e foi encerrado. Nada será removido dos resíduos.";
                    log.Aviso(aviso);
                    return new ResultadoDesinstalador(true, null, true, SituacaoAtual(programa), aviso, ExecutavelPresente(programa));
                }

                Thread.Sleep(250);
            }

            codigo = processo.HasExited ? processo.ExitCode : -1;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return Falha($"Não foi possível iniciar o desinstalador: {ex.Message}", programa);
        }

        // Alguns desinstaladores (NSIS, Squirrel) copiam-se para outro lugar e saem na hora: espera a entrada sumir.
        var situacao = EsperarRemocao(programa, cancelamento);
        var presente = situacao == SituacaoDoPrograma.Removido ? false : ExecutavelPresente(programa);
        var mensagem = situacao == SituacaoDoPrograma.Removido
            ? $"\"{programa.Nome}\" foi removido (código de saída {codigo})."
            : presente
                ? $"{ResultadoDesinstalador.AvisoNaoConcluida} (código {codigo}): \"{programa.Nome}\" ainda aparece como instalado e o executável continua lá."
                : $"O desinstalador terminou (código {codigo}); a entrada de \"{programa.Nome}\" ainda existe, mas o executável sumiu.";
        log.Info(mensagem);
        return new ResultadoDesinstalador(true, codigo, false, situacao, mensagem, presente);
    }

    /// <summary>O executável do programa ainda existe? (DisplayIcon, ou um .exe de verdade na pasta de instalação.)</summary>
    internal static bool ExecutavelPresente(ProgramaInstalado programa)
    {
        var exe = Comandos.ExtrairExecutavel(programa.IconeExibicao);
        if (exe is not null && File.Exists(exe))
        {
            return true;
        }

        var local = programa.LocalInstalacao?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(local) || !Directory.Exists(local))
        {
            return false;
        }

        try
        {
            return Directory.EnumerateFiles(local, "*.exe", SearchOption.TopDirectoryOnly)
                .Any(f => !Path.GetFileName(f).StartsWith("unins", StringComparison.OrdinalIgnoreCase)
                       && !Path.GetFileName(f).StartsWith("uninstall", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public SituacaoDoPrograma SituacaoAtual(ProgramaInstalado programa) =>
        listarInstalados().Any(p => p.NomeChave == programa.NomeChave && p.Origem == programa.Origem)
            ? SituacaoDoPrograma.AindaInstalado
            : SituacaoDoPrograma.Removido;

    private SituacaoDoPrograma EsperarRemocao(ProgramaInstalado programa, CancellationToken cancelamento)
    {
        var fim = DateTime.UtcNow + EsperaPelaRemocao;
        while (true)
        {
            if (SituacaoAtual(programa) == SituacaoDoPrograma.Removido)
            {
                return SituacaoDoPrograma.Removido;
            }

            if (DateTime.UtcNow >= fim || cancelamento.IsCancellationRequested)
            {
                return SituacaoDoPrograma.AindaInstalado;
            }

            Thread.Sleep(1000);
        }
    }

    private ResultadoDesinstalador Falha(string mensagem, ProgramaInstalado programa)
    {
        log.Erro($"Desinstalação de \"{programa.Nome}\": {mensagem}");
        return new ResultadoDesinstalador(false, null, false, SituacaoAtual(programa), mensagem);
    }

    /// <summary>msiexec fica em System32; o resto precisa existir como arquivo no caminho declarado.</summary>
    private static string? ResolverExecutavel(string executavel)
    {
        if (string.Equals(Path.GetFileName(executavel), "msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        }

        return File.Exists(executavel) ? Path.GetFullPath(executavel) : null;
    }

    private static void TentarEncerrar(Process processo)
    {
        try
        {
            processo.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // já terminou
        }
    }
}
