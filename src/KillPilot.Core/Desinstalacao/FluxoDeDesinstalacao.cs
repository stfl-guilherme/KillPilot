using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using KillPilot.Core.Restauracao;

namespace KillPilot.Core.Desinstalacao;

/// <summary>
/// Os 4 passos da desinstalação (Confirmar → Remover → Resíduos → Concluído) como chamadas separadas, para a
/// interface conduzir passo a passo. Aqui não há remoção própria: o desinstalador oficial remove o programa e
/// tudo o que o KillPilot apaga passa pela classe única <see cref="OperacoesDestrutivas"/>.
/// </summary>
public sealed class FluxoDeDesinstalacao(
    PontoDeRestauracao pontos,
    DesinstaladorOficial desinstalador,
    VarreduraResiduos varredura,
    OperacoesDestrutivas operacoes,
    Func<IReadOnlyList<ProgramaInstalado>> listarInstalados)
{
    /// <summary>Monta o fluxo com as peças reais. A simulação pedida pode ser mantida ligada pela <c>TravaDeSeguranca</c>.</summary>
    public static FluxoDeDesinstalacao Criar(bool simulacaoPedida) =>
        CriarCom(simulacaoPedida, new LancadorReal(), new RestauracaoWmi());

    /// <summary>INTERNAL (testes): o mesmo fluxo com lançador de processos e sistema de restauração substituíveis.</summary>
    internal static FluxoDeDesinstalacao CriarCom(bool simulacaoPedida, ILancadorDeProcessos lancador, IRestauracaoDoSistema restauracao)
    {
        var opcoes = new OpcoesQuarentena();
        var log = new LogDeOperacoes(opcoes.PastaDosLogs);
        var operacoes = OperacoesDestrutivas.ComExecutorReal(
            new Protecao.ListaProtecao(Protecao.AmbienteDoSistema.Atual()), new GerenciadorManifesto(opcoes.ArquivoDoManifesto), log, opcoes, simulacaoPedida);
        var leitor = new LeitorProgramas();

        // A MESMA trava das operações destrutivas: simulação efetiva (forçada fora do Sandbox) vale também para o
        // desinstalador oficial e para o ponto de restauração.
        var simulacao = operacoes.Simulacao;
        return new FluxoDeDesinstalacao(
            new PontoDeRestauracao(restauracao, log, simulacao),
            new DesinstaladorOficial(() => leitor.Listar(), log, lancador, simulacao),
            VarreduraResiduos.Padrao(),
            operacoes,
            () => leitor.Listar());
    }

    public OperacoesDestrutivas Operacoes => operacoes;

    /// <summary>Lista de programas de ANTES da remoção: a varredura precisa saber quem são os "outros".</summary>
    public IReadOnlyList<ProgramaInstalado> ProgramasAntes { get; private set; } = [];

    /// <summary>Passo 1 → 2: cria o ponto de restauração. A interface trata os dois tipos de falha com diálogo.</summary>
    public ResultadoPonto CriarPonto(ProgramaInstalado programa) =>
        pontos.Criar($"KillPilot: antes de remover {programa.Nome}");

    /// <summary>O resultado do último desinstalador oficial (null: ele não rodou, como na simulação).</summary>
    public ResultadoDesinstalador? UltimoResultado { get; private set; }

    /// <summary>Só guarda a lista de programas de antes. NÃO executa nada (usado na simulação).</summary>
    public void GuardarListaDeAntes() => ProgramasAntes = listarInstalados();

    /// <summary>Passo 2: guarda a lista atual e roda o desinstalador oficial (com a janela dele, salvo teste).</summary>
    public ResultadoDesinstalador Remover(
        ProgramaInstalado programa, bool silencioso, CancellationToken ct, Func<IReadOnlyList<ProcessoNoJob>, bool>? esperarMais = null)
    {
        GuardarListaDeAntes();
        UltimoResultado = desinstalador.Executar(programa, silencioso, null, ct, esperarMais);
        return UltimoResultado;
    }

    /// <summary>Passo 3: procura resíduos usando a lista de antes (o programa já saiu da lista atual).</summary>
    /// <remarks>
    /// Se o desinstalador rodou e a desinstalação NÃO parece concluída (a chave Uninstall e o executável continuam lá),
    /// ou ele estourou o tempo, devolve lista vazia: nada é oferecido e nada é tocado.
    /// </remarks>
    public IReadOnlyList<Residuo> ProcurarResiduos(ProgramaInstalado programa, CancellationToken ct) =>
        UltimoResultado is { Simulado: false, PodeProcurarResiduos: false }
            ? []
            : varredura.Executar(programa, ProgramasAntes, ct);

    /// <summary>Passo 3 → 4: manda para a quarentena o que o usuário deixou marcado. Um item que falha não impede os outros.</summary>
    public IReadOnlyList<(Residuo Residuo, ResultadoOperacao Resultado)> MoverParaQuarentena(
        ProgramaInstalado programa, IEnumerable<Residuo> marcados)
    {
        var saida = new List<(Residuo, ResultadoOperacao)>();
        foreach (var r in marcados)
        {
            var resultado = r.Tipo switch
            {
                TipoResiduo.Pasta => operacoes.MoverPastaParaQuarentena(r.Caminho, programa.Nome, r.Regra, r.TamanhoBytes),
                TipoResiduo.ChaveRegistro when r.Chave is not null => operacoes.ApagarChaveParaQuarentena(r.Chave, programa.Nome, r.Regra),
                TipoResiduo.ValorRegistro when r.Chave is not null && r.NomeValor is not null =>
                    operacoes.ApagarValorParaQuarentena(r.Chave, r.NomeValor, programa.Nome, r.Regra),
                _ => null,
            };
            if (resultado is not null)
            {
                saida.Add((r, resultado));
            }
        }

        return saida;
    }
}
