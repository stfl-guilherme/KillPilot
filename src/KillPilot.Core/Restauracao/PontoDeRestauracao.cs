using KillPilot.Core.Quarentena;

namespace KillPilot.Core.Restauracao;

public enum ResultadoPontoTipo
{
    /// <summary>O Windows criou o ponto (confirmado: ele aparece na lista depois da chamada).</summary>
    Criado,

    /// <summary>A Proteção do Sistema está desligada. O app NÃO liga: explica como.</summary>
    ProtecaoDesligada,

    /// <summary>O Windows não criou porque já existe um ponto recente (limite de frequência).</summary>
    LimiteDeFrequencia,

    /// <summary>Simulação (ou trava ativa): nenhum ponto foi criado e o Windows nem foi consultado.</summary>
    Simulado,

    /// <summary>Qualquer outra falha, inclusive "o Windows não criou e não sabemos por quê".</summary>
    Falhou,
}

public sealed record PontoExistente(uint Sequencia, DateTime CriadoEm, string Descricao);

public sealed record ResultadoPonto(
    ResultadoPontoTipo Tipo,
    string Mensagem,
    uint? Sequencia = null,
    DateTime? UltimoPontoEm = null,
    uint? CodigoDoWindows = null);

/// <summary>Porta para o WMI, para testar sem criar pontos de verdade.</summary>
public interface IRestauracaoDoSistema
{
    IReadOnlyList<PontoExistente> Listar();

    /// <summary>Chama CreateRestorePoint. Devolve o código de retorno do Windows (0 = sem erro).</summary>
    uint Criar(string descricao);

    /// <summary>Intervalo mínimo entre pontos (só LEITURA; o app nunca altera esse valor).</summary>
    TimeSpan LimiteDeFrequencia();
}

/// <summary>
/// Cria um ponto de restauração e diz com clareza o que aconteceu. Não apaga nada.
///
/// O Windows tem duas falhas bem diferentes, e a segunda é traiçoeira: com o limite de frequência
/// (1 ponto a cada 24 h por padrão) a chamada "dá certo" (código 0) mas NÃO cria o ponto. Por isso
/// o sucesso só é declarado quando um ponto novo aparece na lista depois da chamada.
/// </summary>
public sealed class PontoDeRestauracao(IRestauracaoDoSistema sistema, LogDeOperacoes log, bool simulacao = true)
{
    /// <summary>
    /// INTERNAL (só testes e a build Debug do app, para o verificar-host): cria pontos DE VERDADE sem passar pela trava.
    /// O app distribuído usa <see cref="Desinstalacao.FluxoDeDesinstalacao.Criar"/>, que respeita a trava.
    /// </summary>
    internal static PontoDeRestauracao ParaVerificacaoDoHost(IRestauracaoDoSistema sistema, LogDeOperacoes log) => new(sistema, log, simulacao: false);

    /// <summary>ERROR_SERVICE_DISABLED: o serviço/proteção de restauração está desligado.</summary>
    public const uint ErroServicoDesligado = 1058;

    public ResultadoPonto Criar(string descricao)
    {
        if (simulacao)
        {
            return Registrar(new ResultadoPonto(ResultadoPontoTipo.Simulado, $"SIMULAÇÃO: criaria o ponto de restauração \"{descricao}\"."));
        }

        IReadOnlyList<PontoExistente> antes;
        try
        {
            antes = sistema.Listar();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Registrar(new ResultadoPonto(ResultadoPontoTipo.Falhou, $"Não foi possível ler os pontos de restauração existentes: {ex.Message}"));
        }

        var ultimo = antes.Count == 0 ? (DateTime?)null : antes.Max(p => p.CriadoEm);

        uint codigo;
        try
        {
            codigo = sistema.Criar(descricao);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Registrar(new ResultadoPonto(ResultadoPontoTipo.Falhou, $"O Windows recusou a criação do ponto: {ex.Message}", UltimoPontoEm: ultimo));
        }

        if (codigo == ErroServicoDesligado)
        {
            return Registrar(new ResultadoPonto(
                ResultadoPontoTipo.ProtecaoDesligada,
                "A Proteção do Sistema está desligada (o Windows respondeu que o serviço de restauração está desativado).",
                UltimoPontoEm: ultimo,
                CodigoDoWindows: codigo));
        }

        if (codigo != 0)
        {
            return Registrar(new ResultadoPonto(ResultadoPontoTipo.Falhou, $"O Windows devolveu o código de erro {codigo}.", UltimoPontoEm: ultimo, CodigoDoWindows: codigo));
        }

        IReadOnlyList<PontoExistente> depois;
        try
        {
            depois = sistema.Listar();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Registrar(new ResultadoPonto(ResultadoPontoTipo.Falhou, $"Não foi possível confirmar se o ponto foi criado: {ex.Message}", UltimoPontoEm: ultimo, CodigoDoWindows: codigo));
        }

        var existentes = antes.Select(p => p.Sequencia).ToHashSet();
        var novo = depois.Where(p => !existentes.Contains(p.Sequencia)).OrderByDescending(p => p.CriadoEm).FirstOrDefault();
        if (novo is not null)
        {
            return Registrar(new ResultadoPonto(ResultadoPontoTipo.Criado, $"Ponto de restauração criado: \"{novo.Descricao}\".", novo.Sequencia, novo.CriadoEm, codigo));
        }

        // Código 0 e nenhum ponto novo. Se havia um ponto dentro do limite, é o limite de frequência.
        var limite = sistema.LimiteDeFrequencia();
        if (ultimo is { } data && DateTime.Now - data < limite)
        {
            return Registrar(new ResultadoPonto(
                ResultadoPontoTipo.LimiteDeFrequencia,
                $"O Windows não criou outro ponto porque já existe um de {data:dd/MM/yyyy HH:mm} (limite de {FormatarLimite(limite)} entre pontos).",
                UltimoPontoEm: data,
                CodigoDoWindows: codigo));
        }

        // Sem ponto recente que explique, não chutamos: dizemos o que sabemos.
        return Registrar(new ResultadoPonto(
            ResultadoPontoTipo.Falhou,
            "O Windows respondeu sem erro, mas nenhum ponto novo apareceu e não há ponto recente que explique um limite de frequência. A Proteção do Sistema pode estar desligada neste disco.",
            UltimoPontoEm: ultimo,
            CodigoDoWindows: codigo));
    }

    private static string FormatarLimite(TimeSpan limite) =>
        limite.TotalHours >= 1 ? $"{limite.TotalHours:0.#} h" : $"{limite.TotalMinutes:0} min";

    private ResultadoPonto Registrar(ResultadoPonto resultado)
    {
        var texto = $"Ponto de restauração: {resultado.Tipo}. {resultado.Mensagem}"
            + (resultado.CodigoDoWindows is { } c ? $" (código {c})" : string.Empty);
        if (resultado.Tipo == ResultadoPontoTipo.Criado)
        {
            log.Info(texto);
        }
        else
        {
            log.Aviso(texto);
        }

        return resultado;
    }
}
