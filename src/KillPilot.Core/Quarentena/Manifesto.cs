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

        var texto = File.ReadAllText(Arquivo);
        return JsonSerializer.Deserialize<DadosDoManifesto>(texto, Opcoes)
            ?? throw new InvalidDataException("Manifesto de quarentena vazio ou inválido.");
    }

    /// <summary>Grava em um arquivo temporário e troca, para não deixar o manifesto pela metade.</summary>
    private void Salvar(DadosDoManifesto dados)
    {
        var pasta = Path.GetDirectoryName(Arquivo);
        if (!string.IsNullOrEmpty(pasta))
        {
            Directory.CreateDirectory(pasta);
        }

        var temporario = Arquivo + ".tmp";
        File.WriteAllText(temporario, JsonSerializer.Serialize(dados, Opcoes));
        File.Move(temporario, Arquivo, overwrite: true);
    }
}
