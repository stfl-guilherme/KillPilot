using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KillPilot.Core.Configuracoes;
using KillPilot.Core.Desinstalacao;
using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using KillPilot.Core.Restauracao;
using KillPilot.Core.Seguranca;

namespace KillPilot.App.ViewModels;

public enum PassoDaDesinstalacao
{
    Confirmar,
    Remover,
    Residuos,
    Concluido,
}

/// <summary>Um resíduo com caixa de seleção. Só os Seguros começam marcados.</summary>
public sealed partial class ResiduoMarcavel(Residuo residuo) : ObservableObject
{
    public ResiduoItem Item { get; } = new(residuo);

    public Residuo Residuo { get; } = residuo;

    [ObservableProperty]
    public partial bool Marcado { get; set; } = residuo.MarcadoPorPadrao;
}

/// <summary>
/// Os 4 passos: Confirmar → Remover → Resíduos → Concluído. Em modo simulação (padrão) o desinstalador oficial NÃO é
/// executado e nada é movido: a tela só mostra o que aconteceria.
/// </summary>
public sealed partial class DesinstalacaoViewModel : ObservableObject
{
    private readonly FluxoDeDesinstalacao _fluxo;
    private readonly ConfiguracoesDoApp _configuracoes;
    private CancellationTokenSource? _cancelamento;

    public DesinstalacaoViewModel(ProgramaInstalado programa)
    {
        Programa = programa;
        _configuracoes = ConfiguracoesDoApp.Carregar(ConfiguracoesDoApp.ArquivoPadrao);
        _fluxo = FluxoDeDesinstalacao.Criar(_configuracoes.Simulacao);
        Simulacao = _fluxo.Operacoes.Simulacao;
        AvisoDeTrava = _fluxo.Operacoes.SimulacaoForcadaPelaTrava ? TravaDeSeguranca.Mensagem : string.Empty;
    }

    public ProgramaInstalado Programa { get; }

    /// <summary>Pergunta se continua sem ponto de restauração (a página mostra o diálogo; Cancelar é o padrão).</summary>
    public Func<ResultadoPonto, Task<bool>>? ContinuarSemPonto { get; set; }

    /// <summary>
    /// Tempo-limite do desinstalador: recebe os processos que ainda estão no job e devolve true ("Esperar mais") ou
    /// false ("Parar de esperar"). O KillPilot nunca encerra processos.
    /// </summary>
    public Func<IReadOnlyList<ProcessoNoJob>, Task<bool>>? PerguntarEsperarMais { get; set; }

    public ObservableCollection<ResiduoMarcavel> Arquivos { get; } = [];

    public ObservableCollection<ResiduoMarcavel> Registro { get; } = [];

    public ObservableCollection<string> Relatorio { get; } = [];

    [ObservableProperty]
    public partial PassoDaDesinstalacao Passo { get; set; } = PassoDaDesinstalacao.Confirmar;

    [ObservableProperty]
    public partial bool Simulacao { get; set; }

    [ObservableProperty]
    public partial string AvisoDeTrava { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool Ocupado { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Titulo { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ResumoFinal { get; set; } = string.Empty;

    public string NomeDoPrograma => Programa.Nome;

    public bool NoConfirmar => Passo == PassoDaDesinstalacao.Confirmar;

    public bool NoRemover => Passo == PassoDaDesinstalacao.Remover;

    public bool NosResiduos => Passo == PassoDaDesinstalacao.Residuos;

    public bool NoConcluido => Passo == PassoDaDesinstalacao.Concluido;

    public string TextoDoPasso => Passo switch
    {
        PassoDaDesinstalacao.Confirmar => "Passo 1 de 4 · Confirmar",
        PassoDaDesinstalacao.Remover => "Passo 2 de 4 · Remover",
        PassoDaDesinstalacao.Residuos => "Passo 3 de 4 · Resíduos",
        _ => "Passo 4 de 4 · Concluído",
    };

    partial void OnPassoChanged(PassoDaDesinstalacao value)
    {
        OnPropertyChanged(nameof(NoConfirmar));
        OnPropertyChanged(nameof(NoRemover));
        OnPropertyChanged(nameof(NosResiduos));
        OnPropertyChanged(nameof(NoConcluido));
        OnPropertyChanged(nameof(TextoDoPasso));
    }

    public int QuantidadeMarcada => Arquivos.Concat(Registro).Count(r => r.Marcado);

    public string TextoMarcados => $"{QuantidadeMarcada} marcado(s)";

    public bool TemAvisoDeTrava => AvisoDeTrava.Length > 0;

    [RelayCommand]
    private async Task IniciarAsync()
    {
        if (Ocupado)
        {
            return;
        }

        Ocupado = true;
        _cancelamento = new CancellationTokenSource();
        var ct = _cancelamento.Token;
        try
        {
            Passo = PassoDaDesinstalacao.Remover;

            // Ponto de restauração. O Core decide: em simulação (ou com a trava ativa) devolve Simulado e não toca o Windows.
            if (_configuracoes.CriarPontoDeRestauracao)
            {
                Status = "Criando o ponto de restauração…";
                var ponto = await Task.Run(() => _fluxo.CriarPonto(Programa), ct);
                if (ponto.Tipo == ResultadoPontoTipo.Simulado)
                {
                    Relatorio.Add("Simulação: o ponto de restauração não foi criado.");
                }
                else if (ponto.Tipo != ResultadoPontoTipo.Criado)
                {
                    var continuar = ContinuarSemPonto is not null && await ContinuarSemPonto(ponto);
                    if (!continuar)
                    {
                        Passo = PassoDaDesinstalacao.Confirmar;
                        return;
                    }
                }
            }

            // Desinstalador oficial. O Core decide: em simulação (ou com a trava ativa) devolve Simulado e não lança nada.
            Status = Simulacao ? "Simulação: nada será executado…" : "O desinstalador do programa está aberto. Conclua nele e volte aqui…";
            var resDes = await Task.Run(() => _fluxo.Remover(Programa, silencioso: false, ct, EsperarMais), ct);
            if (resDes.Simulado)
            {
                Relatorio.Add("Simulação: o desinstalador oficial não foi executado.");
            }
            else
            {
                Relatorio.Add(resDes.Mensagem);
                if (!resDes.PodeProcurarResiduos)
                {
                    ResumoFinal = resDes.TempoEsgotado
                        ? $"{resDes.Mensagem} Nada foi movido para a quarentena."
                        : $"{ResultadoDesinstalador.AvisoNaoConcluida}. Nada foi movido para a quarentena.";
                    Passo = PassoDaDesinstalacao.Concluido;
                    return;
                }
            }

            // Resíduos.
            Status = "Procurando resíduos…";
            var residuos = await Task.Run(() => _fluxo.ProcurarResiduos(Programa, ct), ct);
            Arquivos.Clear();
            Registro.Clear();
            foreach (var r in residuos)
            {
                (r.Tipo == TipoResiduo.Pasta ? Arquivos : Registro).Add(new ResiduoMarcavel(r));
            }

            AtualizarMarcados();
            Passo = PassoDaDesinstalacao.Residuos;
        }
        catch (OperationCanceledException)
        {
            Passo = PassoDaDesinstalacao.Confirmar;
        }
        finally
        {
            Ocupado = false;
            Status = string.Empty;
        }
    }

    private bool EsperarMais(IReadOnlyList<ProcessoNoJob> processos) =>
        PerguntarEsperarMais is not null && PerguntarEsperarMais(processos).GetAwaiter().GetResult();

    public void AoMarcar() => AtualizarMarcados();

    private void AtualizarMarcados()
    {
        OnPropertyChanged(nameof(QuantidadeMarcada));
        OnPropertyChanged(nameof(TextoMarcados));
    }

    [RelayCommand]
    private async Task MoverMarcadosAsync()
    {
        if (Ocupado)
        {
            return;
        }

        Ocupado = true;
        try
        {
            var marcados = Arquivos.Concat(Registro).Where(r => r.Marcado).Select(r => r.Residuo).ToList();
            Status = "Movendo para a quarentena…";
            var resultados = await Task.Run(() => _fluxo.MoverParaQuarentena(Programa, marcados));
            var ok = resultados.Count(x => x.Resultado.Tipo is ResultadoTipo.Ok);
            var simulados = resultados.Count(x => x.Resultado.Tipo is ResultadoTipo.Simulado);
            foreach (var (residuo, resultado) in resultados.Where(x => !x.Resultado.Sucesso))
            {
                Relatorio.Add($"Não movido: {residuo.Caminho} ({resultado.Mensagem})");
            }

            ResumoFinal = Simulacao
                ? $"Simulação: {simulados} item(ns) seriam movidos para a quarentena. Nada foi alterado."
                : $"{ok} item(ns) movidos para a quarentena; {resultados.Count - ok} não movidos. Dá para restaurar em Histórico e quarentena.";
            Passo = PassoDaDesinstalacao.Concluido;
        }
        finally
        {
            Ocupado = false;
            Status = string.Empty;
        }
    }

    [RelayCommand]
    private void PularResiduos()
    {
        ResumoFinal = "Nenhum resíduo foi movido.";
        Passo = PassoDaDesinstalacao.Concluido;
    }

    public void Cancelar() => _cancelamento?.Cancel();

    /// <summary>Só para o modo de captura de tela: mostra um passo com dados de exemplo, sem executar nada.</summary>
    internal void PrepararParaCaptura(PassoDaDesinstalacao passo)
    {
        Status = "O desinstalador do programa está aberto. Conclua nele e volte aqui…";
        if (passo is PassoDaDesinstalacao.Residuos or PassoDaDesinstalacao.Concluido)
        {
            Arquivos.Add(new ResiduoMarcavel(new Residuo(TipoResiduo.Pasta, @"C:\Program Files\7-Zip", SeloResiduo.Seguro, "F1", "Pasta de instalação do programa", 5_800_000)));
            Arquivos.Add(new ResiduoMarcavel(new Residuo(TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\7-Zip", SeloResiduo.Provavel, "F4", "Dados do usuário com o nome do programa; pode ter configurações", 12_000)));
            Registro.Add(new ResiduoMarcavel(new Residuo(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Igor Pavlov", SeloResiduo.Verificar, "R5", "Chave do editor; confira antes de mover")));
            AtualizarMarcados();
        }

        ResumoFinal = "Exemplo: 2 item(ns) movidos para a quarentena. Dá para restaurar em Histórico e quarentena.";
        Passo = passo;
    }
}
