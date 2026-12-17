using KillPilot.Core.Protecao;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>Disco falso em memória para testar a varredura sem tocar no disco.</summary>
public sealed class ArquivosFalsos : ISistemaDeArquivos
{
    private readonly HashSet<string> _pastas = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _arquivos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _tamanhos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<EntradaDeDisco>> _entradas = new(StringComparer.OrdinalIgnoreCase);

    public ArquivosFalsos Pasta(string caminho, long tamanho = 1024)
    {
        for (var p = caminho.TrimEnd('\\'); !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            _pastas.Add(p);
        }

        _tamanhos[caminho.TrimEnd('\\')] = tamanho;
        return this;
    }

    public ArquivosFalsos Arquivo(string caminho)
    {
        _arquivos.Add(caminho);
        Pasta(Path.GetDirectoryName(caminho)!);
        return this;
    }

    /// <summary>Declara o conteúdo de uma pasta (para a regra de arquivos de usuário).</summary>
    public ArquivosFalsos Conteudo(string pasta, params string[] nomes)
    {
        _entradas[pasta.TrimEnd('\\')] = [.. nomes.Select(n => new EntradaDeDisco(n.TrimEnd('/'), n.EndsWith('/')))];
        return this;
    }

    public bool PastaExiste(string caminho) => _pastas.Contains(caminho.TrimEnd('\\'));

    public bool ArquivoExiste(string caminho) => _arquivos.Contains(caminho);

    public IReadOnlyList<string> Subpastas(string pasta) =>
        [.. _pastas.Where(p => string.Equals(Path.GetDirectoryName(p), pasta.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))];

    public long? TamanhoDaPasta(string pasta, CancellationToken cancelamento) =>
        _tamanhos.TryGetValue(pasta.TrimEnd('\\'), out var t) ? t : null;

    public IReadOnlyList<EntradaDeDisco> Entradas(string pasta, int profundidade, int maximo) =>
        _entradas.TryGetValue(pasta.TrimEnd('\\'), out var e) ? e : [];
}

/// <summary>Registro falso em memória.</summary>
public sealed class RegistroFalso : IRegistro
{
    private readonly Dictionary<string, Dictionary<string, object?>> _chaves = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Cria a chave (e as ancestrais) pelo caminho LÓGICO: HKLM\SOFTWARE\WOW6432Node\X.</summary>
    public RegistroFalso Chave(string logico, params (string Nome, object? Dado)[] valores)
    {
        for (var p = logico; p.Contains('\\'); p = p[..p.LastIndexOf('\\')])
        {
            _chaves.TryAdd(p, []);
        }

        _chaves.TryAdd(logico, []);
        foreach (var (nome, dado) in valores)
        {
            _chaves[logico][nome] = dado;
        }

        return this;
    }

    private static string Logico(RaizRegistro raiz, VisaoRegistro visao, string caminho) =>
        ListaProtecao.CaminhoLogico(raiz, visao, caminho) ?? throw new ArgumentException(caminho);

    public bool ChaveExiste(RaizRegistro raiz, VisaoRegistro visao, string caminho) => _chaves.ContainsKey(Logico(raiz, visao, caminho));

    public IReadOnlyList<string> Subchaves(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        var pai = Logico(raiz, visao, caminho);
        return [.. _chaves.Keys
            .Where(k => k.StartsWith(pai + @"\", StringComparison.OrdinalIgnoreCase) && !k[(pai.Length + 1)..].Contains('\\'))
            .Select(k => k[(pai.Length + 1)..])];
    }

    public IReadOnlyList<ValorDeRegistro> Valores(RaizRegistro raiz, VisaoRegistro visao, string caminho) =>
        _chaves.TryGetValue(Logico(raiz, visao, caminho), out var v)
            ? [.. v.Select(par => new ValorDeRegistro(par.Key, par.Value is string ? RegistryValueKind.String : RegistryValueKind.Binary, par.Value))]
            : [];
}
