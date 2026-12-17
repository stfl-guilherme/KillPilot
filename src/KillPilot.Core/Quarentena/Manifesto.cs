using System.Text.Json;
using System.Text.Json.Serialization;
using KillPilot.Core.Protecao;

namespace KillPilot.Core.Quarentena;

public enum EstadoItem
{
    /// <summary>Gravado antes de mexer; se o app cair no meio, fica assim.</summary>
    EmAndamento,
    EmQuarentena,
    Restaurado,
    ApagadoDefinitivamente,
}

public enum TipoItem
{
    Pasta,
    ChaveRegistro,
    ValorRegistro,
}

/// <summary>Um item na quarentena. É o que o manifesto guarda: tudo que é preciso para restaurar.</summary>
public sealed class ItemQuarentena
{
    public Guid Id { get; set; }

    public string Programa { get; set; } = string.Empty;

    public TipoItem Tipo { get; set; }

    public EstadoItem Estado { get; set; }

    public DateTime DataUtc { get; set; }

    /// <summary>Regra de resíduo que o classificou (F2, R8...), para o histórico.</summary>
    public string Regra { get; set; } = string.Empty;

    public long? TamanhoBytes { get; set; }

    // ---- pastas ----

    /// <summary>Caminho original da pasta.</summary>
    public string? CaminhoOriginal { get; set; }

    /// <summary>ID do volume (não a letra) onde a pasta estava e onde fica a quarentena dela.</summary>
    public string? VolumeId { get; set; }

    /// <summary>Caminho da pasta na quarentena, RELATIVO à raiz do volume.</summary>
    public string? CaminhoNaQuarentena { get; set; }

    // ---- registro ----

    public RaizRegistro? Raiz { get; set; }

    public VisaoRegistro? Visao { get; set; }

    /// <summary>Chave (para ChaveRegistro) ou chave que continha o valor (para ValorRegistro).</summary>
    public string? CaminhoChave { get; set; }

    /// <summary>Arquivo .reg exportado antes de apagar a chave.</summary>
    public string? ArquivoReg { get; set; }

    // ---- valores soltos (Run) ----

    public string? NomeValor { get; set; }

    /// <summary>Tipo do valor (String, ExpandString, DWord, QWord, Binary, MultiString).</summary>
    public string? TipoValor { get; set; }

    /// <summary>Dado serializado (ver <see cref="SerializadorDeValor"/>).</summary>
    public string? DadoValor { get; set; }

    /// <summary>Texto para mostrar o que foi removido.</summary>
    [JsonIgnore]
    public string Descricao => Tipo switch
    {
        TipoItem.Pasta => CaminhoOriginal ?? string.Empty,
        TipoItem.ChaveRegistro => ListaProtecao.CaminhoLogico(Raiz ?? RaizRegistro.CurrentUser, Visao ?? VisaoRegistro.Visao64, CaminhoChave ?? string.Empty) ?? string.Empty,
        _ => $"{ListaProtecao.CaminhoLogico(Raiz ?? RaizRegistro.CurrentUser, Visao ?? VisaoRegistro.Visao64, CaminhoChave ?? string.Empty)} [{NomeValor}]",
    };
}

public sealed class DadosDoManifesto
{
    public int Versao { get; set; } = 1;

    public List<ItemQuarentena> Itens { get; set; } = [];
}

/// <summary>Lê e grava o manifesto central (JSON). Seguro para uso por várias threads.</summary>
public sealed class GerenciadorManifesto(string arquivo)
{
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _trava = new();

    public string Arquivo { get; } = arquivo;

    public IReadOnlyList<ItemQuarentena> Itens()
    {
        lock (_trava)
        {
            return [.. Carregar().Itens];
        }
    }

    public ItemQuarentena? Obter(Guid id)
    {
        lock (_trava)
        {
            return Carregar().Itens.FirstOrDefault(i => i.Id == id);
        }
    }

    /// <summary>Adiciona ou substitui (pelo Id) e grava.</summary>
    public void Gravar(ItemQuarentena item)
    {
        lock (_trava)
        using (EntreProcessos())
        {
            var dados = Carregar();
            var indice = dados.Itens.FindIndex(i => i.Id == item.Id);
            if (indice >= 0)
            {
                dados.Itens[indice] = item;
            }
            else
            {
                dados.Itens.Add(item);
            }

            Salvar(dados);
        }
    }

    /// <summary>Tira um item do manifesto (usado quando a operação falhou antes de mexer em algo).</summary>
    public void Esquecer(Guid id)
    {
        lock (_trava)
        using (EntreProcessos())
        {
            var dados = Carregar();
            if (dados.Itens.RemoveAll(i => i.Id == id) > 0)
            {
                Salvar(dados);
            }
        }
    }

    private DadosDoManifesto Carregar()
    {
        if (!File.Exists(Arquivo))
        {
            return new DadosDoManifesto();
        }

        try
        {
            return Ler(Arquivo);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            // Principal ilegível (ex.: queda de energia no meio da troca): usa a última cópia boa.
            if (File.Exists(Arquivo + ".bak"))
            {
                return Ler(Arquivo + ".bak");
            }

            throw;
        }
    }

    private static DadosDoManifesto Ler(string arquivo) =>
        JsonSerializer.Deserialize<DadosDoManifesto>(File.ReadAllText(arquivo), Opcoes)
            ?? throw new InvalidDataException("Manifesto de quarentena vazio ou inválido.");

    /// <summary>Um mutex nomeado: duas instâncias do app não gravam o manifesto ao mesmo tempo (perderiam itens).</summary>
    private IDisposable EntreProcessos()
    {
        var nome = @"Local\KillPilotManifesto-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(Arquivo).ToLowerInvariant())))[..16];
        var mutex = new Mutex(false, nome);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(15)))
            {
                throw new IOException("O manifesto está em uso por outra instância do KillPilot.");
            }
        }
        catch (AbandonedMutexException)
        {
            // a outra instância caiu segurando o mutex: seguimos, o arquivo é gravado de forma atômica.
        }

        return new LiberaMutex(mutex);
    }

    private sealed class LiberaMutex(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    /// <summary>Grava em um arquivo temporário e troca, para não deixar o manifesto pela metade.</summary>
    private void Salvar(DadosDoManifesto dados)
    {
        var pasta = Path.GetDirectoryName(Arquivo);
        if (!string.IsNullOrEmpty(pasta))
        {
            Directory.CreateDirectory(pasta);
        }

        // Grava no temporário e força o disco (Flush(true)); guarda a versão anterior como .bak; só então troca.
        var temporario = Arquivo + ".tmp";
        using (var fluxo = new FileStream(temporario, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(dados, Opcoes));
            fluxo.Write(bytes);
            fluxo.Flush(flushToDisk: true);
        }

        if (File.Exists(Arquivo))
        {
            File.Copy(Arquivo, Arquivo + ".bak", overwrite: true);
        }

        File.Move(temporario, Arquivo, overwrite: true);
    }
}
