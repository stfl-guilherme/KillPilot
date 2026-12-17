using System.ComponentModel;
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
    bool ExecutavelAindaExiste = false,
    bool Simulado = false)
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
public sealed class DesinstaladorOficial(
    Func<IReadOnlyList<ProgramaInstalado>> listarInstalados,
    LogDeOperacoes log,
    ILancadorDeProcessos lancador,
    bool simulacao = true)
{
    private static readonly string[] Navegadores = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "iexplore", "waterfox"];

    /// <summary>Navegador aberto pelo desinstalador (página "obrigado") não conta como "ainda está desinstalando".</summary>
    private static bool EhNavegador(ProcessoNoJob p) => Navegadores.Contains(p.Nome, StringComparer.OrdinalIgnoreCase);

    /// <summary>Quanto esperar a entrada sumir depois que o processo terminou (alguns desinstaladores se relançam).</summary>
    public TimeSpan EsperaPelaRemocao { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Tempo máximo para a árvore inteira de processos terminar (usado quando <c>limite</c> não é informado).</summary>
    public TimeSpan LimitePadrao { get; init; } = TimeSpan.FromMinutes(30);

    /// <param name="esperarMais">
    /// Chamado quando o tempo-limite estoura, com os processos que ainda estão no job. Devolve true para esperar mais um
    /// período, false para PARAR DE ESPERAR. Sem ele, estourar o tempo = parar de esperar. NENHUM processo é encerrado pelo app.
    /// </param>
    public ResultadoDesinstalador Executar(
        ProgramaInstalado programa, bool silencioso, TimeSpan? limite, CancellationToken cancelamento = default,
        Func<IReadOnlyList<ProcessoNoJob>, bool>? esperarMais = null)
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

        // Simulação / trava: NADA é lançado.
        if (simulacao)
        {
            var aviso = $"SIMULAÇÃO: executaria o desinstalador de \"{programa.Nome}\": {executavel} {comando.Argumentos}";
            log.Info(aviso);
            return new ResultadoDesinstalador(false, null, false, SituacaoAtual(programa), aviso, Simulado: true);
        }

        log.Info($"Desinstalando \"{programa.Nome}\": {executavel} {comando.Argumentos}");
        int codigo;
        var espera = limite ?? LimitePadrao;
        try
        {
            using var processo = lancador.Iniciar(executavel, comando.Argumentos);

            // Espera o processo E todos os que ele disparar. NUNCA encerra nada.
            var fim = DateTime.UtcNow + espera;
            while (true)
            {
                var ativos = processo.ProcessosAtivos().Where(p => !EhNavegador(p)).ToList();
                if (processo.Terminou && ativos.Count == 0)
                {
                    break;
                }

                if (cancelamento.IsCancellationRequested)
                {
                    var msg = "Você saiu da tela: o KillPilot parou de esperar. O desinstalador continua rodando (nada foi encerrado) e nenhum resíduo será procurado.";
                    log.Aviso(msg);
                    return new ResultadoDesinstalador(true, null, true, SituacaoAtual(programa), msg, ExecutavelPresente(programa));
                }

                if (DateTime.UtcNow >= fim)
                {
                    if (esperarMais?.Invoke(ativos) == true)
                    {
                        fim = DateTime.UtcNow + espera;
                        continue;
                    }

                    var aviso = $"Parou de esperar o desinstalador de \"{programa.Nome}\" ({ativos.Count} processo(s) ainda no job). Nada foi encerrado e nenhum resíduo será procurado.";
                    log.Aviso(aviso);
                    return new ResultadoDesinstalador(true, null, true, SituacaoAtual(programa), aviso, ExecutavelPresente(programa));
                }

                Thread.Sleep(250);
            }

            codigo = processo.CodigoDeSaida ?? -1;
        }
        catch (Win32Exception ex)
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

}
