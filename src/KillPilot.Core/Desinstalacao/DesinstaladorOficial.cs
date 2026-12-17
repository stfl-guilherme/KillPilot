using System.ComponentModel;
using System.Diagnostics;
using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;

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
    string Mensagem)
{
    public bool Removido => Situacao == SituacaoDoPrograma.Removido;
}

/// <summary>
/// Roda o desinstalador oficial do programa e ESPERA terminar. Não apaga nada por conta própria (rodar o
/// desinstalador do próprio programa não passa pela classe de operações destrutivas: é o programa que se remove).
/// </summary>
public sealed class DesinstaladorOficial(Func<IReadOnlyList<ProgramaInstalado>> listarInstalados, LogDeOperacoes log)
{
    /// <summary>Quanto esperar a entrada sumir depois que o processo terminou (alguns desinstaladores se relançam).</summary>
    public TimeSpan EsperaPelaRemocao { get; init; } = TimeSpan.FromSeconds(30);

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
        try
        {
            var info = new ProcessStartInfo(executavel, comando.Argumentos) { UseShellExecute = false };
            using var processo = Process.Start(info) ?? throw new InvalidOperationException("O processo não iniciou.");
            using var registro = cancelamento.Register(() => TentarEncerrar(processo));
            if (!processo.WaitForExit(limite is { } l ? (int)l.TotalMilliseconds : Timeout.Infinite))
            {
                TentarEncerrar(processo);
                log.Aviso($"O desinstalador de \"{programa.Nome}\" passou do tempo limite e foi encerrado.");
                return new ResultadoDesinstalador(true, null, true, SituacaoAtual(programa), "O desinstalador demorou demais e foi encerrado.");
            }

            codigo = processo.ExitCode;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return Falha($"Não foi possível iniciar o desinstalador: {ex.Message}", programa);
        }

        // Alguns desinstaladores (NSIS, Squirrel) copiam-se para outro lugar e saem na hora: espera a entrada sumir.
        var situacao = EsperarRemocao(programa, cancelamento);
        var mensagem = situacao == SituacaoDoPrograma.Removido
            ? $"\"{programa.Nome}\" foi removido (código de saída {codigo})."
            : $"O desinstalador terminou (código {codigo}), mas \"{programa.Nome}\" ainda aparece como instalado.";
        log.Info(mensagem);
        return new ResultadoDesinstalador(true, codigo, false, situacao, mensagem);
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
