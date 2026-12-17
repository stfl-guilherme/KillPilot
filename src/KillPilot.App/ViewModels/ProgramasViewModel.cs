using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KillPilot.Core.Programas;
using Microsoft.UI.Dispatching;

namespace KillPilot.App.ViewModels;

public enum ColunaOrdenacao
{
    Nome,
    Tamanho,
    DataInstalacao,
}

/// <summary>Tela Programas: lista, busca, filtros, ordenação e detalhes (somente leitura).</summary>
public sealed partial class ProgramasViewModel : ObservableObject
{
    private readonly DispatcherQueue _ui = DispatcherQueue.GetForCurrentThread();
    private readonly List<ProgramaItem> _todos = [];
    private readonly DispatcherQueueTimer _atualizacao;
    private CancellationTokenSource? _cancelamento;
    private bool _tamanhoMudou;

    public ProgramasViewModel()
    {
        // Vários tamanhos terminam quase juntos: agrupa as atualizações para a lista não "pular".
        _atualizacao = _ui.CreateTimer();
        _atualizacao.Interval = TimeSpan.FromMilliseconds(700);
        _atualizacao.IsRepeating = false;
        _atualizacao.Tick += (_, _) =>
        {
            if (_tamanhoMudou)
            {
                _tamanhoMudou = false;
                Reaplicar();
            }
        };
    }

    public ObservableCollection<ProgramaItem> Exibidos { get; } = [];

    [ObservableProperty]
    public partial bool Carregando { get; set; }

    [ObservableProperty]
    public partial string Busca { get; set; } = string.Empty;

    [ObservableProperty]
    public partial FiltroProgramas Filtro { get; set; } = FiltroProgramas.Todos;

    [ObservableProperty]
    public partial ColunaOrdenacao Coluna { get; set; } = ColunaOrdenacao.Tamanho;

    [ObservableProperty]
    public partial bool Descendente { get; set; } = true;

    [ObservableProperty]
    public partial ProgramaItem? Selecionado { get; set; }

    [ObservableProperty]
    public partial string Resumo { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool SemResultados { get; set; }

    public IReadOnlyList<ProgramaInstalado> TodosOsProgramas => [.. _todos.Select(p => p.Programa)];

    public bool TemSelecionado => Selecionado is not null;

    public async Task CarregarAsync()
    {
        Cancelar();
        Carregando = true;
        try
        {
            var lista = await Task.Run(() => new LeitorProgramas().Listar());
            _todos.Clear();
            _todos.AddRange(lista.Select(p => new ProgramaItem(p)));
            Reaplicar();
            IniciarCalculoDeTamanhos();
        }
        finally
        {
            Carregando = false;
        }
    }

    public void Cancelar()
    {
        _atualizacao.Stop();
        _cancelamento?.Cancel();
        _cancelamento = null;
    }

    /// <summary>Alterna entre crescente e decrescente se for a mesma coluna.</summary>
    public void Ordenar(ColunaOrdenacao coluna)
    {
        if (Coluna == coluna)
        {
            Descendente = !Descendente;
        }
        else
        {
            Coluna = coluna;
            // Nome começa crescente; tamanho e data, do maior/mais novo para o menor.
            Descendente = coluna != ColunaOrdenacao.Nome;
        }
    }

    partial void OnBuscaChanged(string value) => Reaplicar();

    partial void OnFiltroChanged(FiltroProgramas value) => Reaplicar();

    partial void OnColunaChanged(ColunaOrdenacao value) => Reaplicar();

    partial void OnDescendenteChanged(bool value) => Reaplicar();

    partial void OnSelecionadoChanged(ProgramaItem? value) => OnPropertyChanged(nameof(TemSelecionado));

    private void Reaplicar()
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        IEnumerable<ProgramaItem> consulta = _todos.Where(p =>
            RegrasDeLista.CorrespondeBusca(Busca, p.Nome, p.Programa.Editor)
            && RegrasDeLista.Corresponde(Filtro, p.TamanhoBytes, p.DataInstalacao, hoje));

        consulta = Ordenar(consulta);

        var anterior = Selecionado;
        Exibidos.Clear();
        foreach (var item in consulta)
        {
            Exibidos.Add(item);
        }

        Selecionado = anterior is not null && Exibidos.Contains(anterior) ? anterior : null;
        SemResultados = Exibidos.Count == 0 && !Carregando;
        AtualizarResumo();
    }

    private IEnumerable<ProgramaItem> Ordenar(IEnumerable<ProgramaItem> itens)
    {
        var comparadorTexto = StringComparer.CurrentCultureIgnoreCase;
        return Coluna switch
        {
            // Sem tamanho ou sem data ("—") ficam sempre no fim, em qualquer direção.
            ColunaOrdenacao.Tamanho => OrdenarNulosPorUltimo(itens, p => p.TamanhoBytes),
            ColunaOrdenacao.DataInstalacao => OrdenarNulosPorUltimo(itens, p => p.DataInstalacao),
            _ => Descendente
                ? itens.OrderByDescending(p => p.Nome, comparadorTexto)
                : itens.OrderBy(p => p.Nome, comparadorTexto),
        };
    }

    private IEnumerable<ProgramaItem> OrdenarNulosPorUltimo<T>(IEnumerable<ProgramaItem> itens, Func<ProgramaItem, T?> chave)
        where T : struct, IComparable<T>
    {
        var comValor = itens.Where(p => chave(p).HasValue);
        var semValor = itens.Where(p => !chave(p).HasValue);
        var ordenados = Descendente
            ? comValor.OrderByDescending(p => chave(p)!.Value)
            : comValor.OrderBy(p => chave(p)!.Value);
        return ordenados.Concat(semValor.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase));
    }

    private void AtualizarResumo()
    {
        var total = _todos.Sum(p => p.TamanhoBytes ?? 0);
        var calculando = _todos.Any(p => p.CalculandoTamanho);
        Resumo = $"{_todos.Count} programas instalados · {FormatadorTamanho.Formatar(total)} no total"
                 + (calculando ? " (calculando…)" : string.Empty);
    }

    /// <summary>Tamanho ausente no registro: calcula a pasta de instalação em segundo plano, dois por vez.</summary>
    private void IniciarCalculoDeTamanhos()
    {
        var cancelamento = new CancellationTokenSource();
        _cancelamento = cancelamento;
        var limite = new SemaphoreSlim(2);

        foreach (var item in _todos.Where(p => p.TamanhoBytes is null && p.TemLocal))
        {
            item.CalculandoTamanho = true;
            _ = CalcularAsync(item, limite, cancelamento.Token);
        }

        AtualizarResumo();
    }

    private async Task CalcularAsync(ProgramaItem item, SemaphoreSlim limite, CancellationToken token)
    {
        long? tamanho = null;
        try
        {
            await limite.WaitAsync(token);
            try
            {
                tamanho = await CalculadoraTamanhoPasta.CalcularAsync(item.LocalTexto, token);
            }
            finally
            {
                limite.Release();
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _ui.TryEnqueue(() =>
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            item.TamanhoBytes = tamanho;
            item.CalculandoTamanho = false;
            _tamanhoMudou = true;
            _atualizacao.Stop();
            _atualizacao.Start();
        });
    }

    [RelayCommand]
    private void AbrirPasta()
    {
        if (Selecionado is { TemLocal: true } item)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe")
            {
                ArgumentList = { item.LocalTexto },
                UseShellExecute = true,
            });
        }
    }

    [RelayCommand]
    private void CopiarChave()
    {
        if (Selecionado is null)
        {
            return;
        }

        var pacote = new Windows.ApplicationModel.DataTransfer.DataPackage();
        pacote.SetText(Selecionado.Programa.CaminhoChave);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(pacote);
    }
}
