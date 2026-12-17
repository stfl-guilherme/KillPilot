using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using KillPilot.Core.Configuracoes;
using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;
using Microsoft.UI.Xaml;

namespace KillPilot.App.ViewModels;

/// <summary>Uma linha da quarentena.</summary>
public sealed class ItemDaQuarentena(ItemQuarentena item, DateTime agoraUtc)
{
    public ItemQuarentena Item { get; } = item;

    public string Programa => Item.Programa;

    public string Descricao => Item.Descricao;

    public string NomeRestaurar => $"Restaurar {Programa}: {Descricao}";

    public string NomeApagar => Vencido ? $"Apagar definitivamente (prazo vencido) {Programa}: {Descricao}" : $"Apagar definitivamente {Programa}: {Descricao}";

    public bool EmQuarentena => Item.Estado == EstadoItem.EmQuarentena;

    public bool DiscoIndisponivel => EmQuarentena && OperacoesDestrutivas.DiscoIndisponivel(Item);

    public bool PodeRestaurar => EmQuarentena && !DiscoIndisponivel;

    public string Detalhe
    {
        get
        {
            var partes = new List<string> { $"regra {Item.Regra}", Item.DataUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm") };
            if (Item.TamanhoBytes is not null)
            {
                partes.Add(FormatadorTamanho.Formatar(Item.TamanhoBytes));
            }

            return string.Join(" · ", partes);
        }
    }

    public string Estado => Item.Estado switch
    {
        EstadoItem.EmQuarentena => PoliticaDaQuarentena.TextoDoContador(Item, agoraUtc),
        EstadoItem.Restaurado => "Restaurado",
        EstadoItem.ApagadoDefinitivamente => "Apagado definitivamente",
        _ => "Em andamento",
    };

    private bool Vencido => EmQuarentena && PoliticaDaQuarentena.Vencido(Item, agoraUtc);

    public Visibility ApagarNormal => Vencido ? Visibility.Collapsed : Visibility.Visible;

    public Visibility ApagarEmDestaque => Vencido ? Visibility.Visible : Visibility.Collapsed;

    private bool Alerta => EmQuarentena && PoliticaDaQuarentena.EmAlerta(Item, agoraUtc);

    public Visibility ContadorAmbar => Alerta ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ContadorNormal => Alerta ? Visibility.Collapsed : Visibility.Visible;

    public Visibility AvisoDeDisco => DiscoIndisponivel ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Acoes => EmQuarentena ? Visibility.Visible : Visibility.Collapsed;

    public override string ToString() => $"{Programa}: {Descricao}, {Estado}";
}

/// <summary>Histórico e quarentena: linha do tempo do manifesto, restaurar e apagar definitivamente.</summary>
public sealed partial class HistoricoViewModel : ObservableObject
{
    public ObservableCollection<ItemDaQuarentena> Itens { get; } = [];

    [ObservableProperty]
    public partial bool Vazio { get; set; }

    public bool TemItens => !Vazio;

    partial void OnVazioChanged(bool value) => OnPropertyChanged(nameof(TemItens));

    [ObservableProperty]
    public partial string TotalOcupado { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool Carregando { get; set; }

    [ObservableProperty]
    public partial string Mensagem { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool TemMensagem { get; set; }

    [ObservableProperty]
    public partial bool MensagemDeErro { get; set; }

    [ObservableProperty]
    public partial string Erro { get; set; } = string.Empty;

    public bool TemErro => Erro.Length > 0;

    partial void OnErroChanged(string value) => OnPropertyChanged(nameof(TemErro));

    private static bool Simulacao() => ConfiguracoesDoApp.Carregar(ConfiguracoesDoApp.ArquivoPadrao).Simulacao;

    public async Task CarregarAsync()
    {
        Carregando = true;
        Erro = string.Empty;
        try
        {
            var agora = DateTime.UtcNow;
            var itens = await Task.Run(() => new GerenciadorManifesto(new OpcoesQuarentena().ArquivoDoManifesto).Itens()
                .Where(i => i.Estado != EstadoItem.EmAndamento)
                .OrderByDescending(i => i.DataUtc)
                .Select(i => new ItemDaQuarentena(i, agora))
                .ToList());
            Itens.Clear();
            foreach (var i in itens)
            {
                Itens.Add(i);
            }

            Vazio = Itens.Count == 0;
            TotalOcupado = Vazio
                ? string.Empty
                : $"Ocupado pela quarentena: {FormatadorTamanho.Formatar(PoliticaDaQuarentena.TotalOcupado(itens.Select(i => i.Item)))} · {itens.Count(i => i.EmQuarentena)} item(ns) guardado(s)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Erro = $"Não foi possível ler o histórico: {ex.Message}";
        }
        finally
        {
            Carregando = false;
        }
    }

#if DEBUG
    /// <summary>Só para capturas de tela (build Debug): itens de exemplo, sem tocar no manifesto real.</summary>
    internal void PrepararParaCaptura()
    {
        var agora = DateTime.UtcNow;
        ItemQuarentena Novo(string programa, string caminho, int dias, long bytes, string? volume = null) => new()
        {
            Id = Guid.NewGuid(), Programa = programa, Regra = "F1", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena,
            DataUtc = agora.AddDays(-dias), CaminhoOriginal = caminho, TamanhoBytes = bytes, VolumeId = volume,
        };
        var itens = new[]
        {
            Novo("7-Zip 24.08 (x64)", @"C:\Program Files\7-Zip", 3, 5_800_000),
            Novo("VLC media player", @"C:\Users\maria\AppData\Roaming\vlc", 10, 2_400_000),
            Novo("Discord", @"D:\Jogos\Discord", 12, 310_000_000, @"\?\Volume{00000000-0000-0000-0000-000000000000}\"),
            Novo("Notepad++", @"C:\Program Files\Notepad++", 40, 12_000_000),
        };
        Itens.Clear();
        foreach (var i in itens)
        {
            Itens.Add(new ItemDaQuarentena(i, agora));
        }

        Vazio = false;
        TotalOcupado = $"Ocupado pela quarentena: {FormatadorTamanho.Formatar(PoliticaDaQuarentena.TotalOcupado(itens))} · {itens.Length} item(ns) guardado(s)";
    }
#endif

    public async Task RestaurarAsync(ItemDaQuarentena linha)
    {
        var r = await Task.Run(() => OperacoesDestrutivas.Criar(Simulacao()).Restaurar(linha.Item.Id));
        Mensagem = r.Mensagem;
        MensagemDeErro = !r.Sucesso;
        TemMensagem = true;
        await CarregarAsync();
    }

    public async Task ApagarAsync(ItemDaQuarentena linha)
    {
        var r = await Task.Run(() => OperacoesDestrutivas.Criar(Simulacao()).ApagarDefinitivamente(linha.Item.Id));
        Mensagem = r.Mensagem;
        MensagemDeErro = !r.Sucesso;
        TemMensagem = true;
        await CarregarAsync();
    }
}
