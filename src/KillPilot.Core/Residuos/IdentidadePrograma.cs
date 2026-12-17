using KillPilot.Core.Programas;
using KillPilot.Core.Protecao;

namespace KillPilot.Core.Residuos;

public enum Casamento
{
    Nenhum,
    Parcial,
    Contem,
    SoEditor,
    Exato,

    /// <summary>Usado só internamente: pasta do programa dentro da pasta do editor.</summary>
    EditorPrograma,
}

/// <summary>O que se sabe de um programa e como comparar nomes de pastas e chaves com ele.</summary>
public sealed class IdentidadePrograma
{
    private static readonly string[] ExecutaveisSemSentido =
    [
        "uninstall", "unins", "setup", "update", "updater", "installer", "msiexec", "install",
        "launcher", "client", "service", "helper", "node", "python", "java", "electron", "server", "crashpad", "bootstrap", "runtime",
    ];

    private readonly string[] _tokens;
    private readonly string? _nomeCompacto;
    private readonly string? _chaveCompacta;
    private readonly string? _exeCompacto;
    private readonly string[] _tokensSignificativos;

    public IdentidadePrograma(ProgramaInstalado programa, AmbienteDoSistema ambiente, ISistemaDeArquivos arquivos)
    {
        Programa = programa;
        _tokens = [.. Normalizador.TokensDoNome(programa.Nome)];
        _nomeCompacto = ComoNome(Normalizador.Compacto(_tokens));
        EditorCompacto = Normalizador.Compacto(Normalizador.TokensDoEditor(programa.Editor));
        _chaveCompacta = Normalizador.PareceGuid(programa.NomeChave)
            ? null
            : ComoNome(Normalizador.Compacto(Normalizador.TokensDoNome(programa.NomeChave)));

        var exe = Comandos.ExtrairExecutavel(programa.IconeExibicao) ?? Comandos.ExtrairExecutavel(programa.ComandoDesinstalar);
        _exeCompacto = exe is null ? null : ComoNome(Normalizador.Compacto(Normalizador.TokensDoNome(Path.GetFileNameWithoutExtension(exe))));
        if (_exeCompacto is not null && ExecutaveisSemSentido.Any(_exeCompacto.StartsWith))
        {
            _exeCompacto = null;
        }

        _tokensSignificativos = [.. _tokens.Where(t => t.Length >= 3 && !NomesGenericos.EhGenerico(t)).Distinct()];

        var limpo = programa.LocalInstalacao?.Trim().Trim('"');
        // Raiz de disco ("C:\") nunca é InstallLocation: seria o disco inteiro.
        InstallLocation = !string.IsNullOrWhiteSpace(limpo) && Path.IsPathRooted(limpo) && !EhRaizDeDisco(limpo) && arquivos.PastaExiste(limpo)
            ? Path.TrimEndingDirectorySeparator(limpo)
            : null;
        // A "pasta do programa" vem SÓ do InstallLocation ou do DisplayIcon (nunca do UninstallString nem do MsiExec),
        // e só se estiver dentro de Program Files, ProgramData ou AppData.
        var icone = Comandos.ExtrairExecutavel(programa.IconeExibicao);
        PastaDoPrograma = InstallLocation is not null && DentroDeRaizConhecida(InstallLocation, ambiente)
            ? InstallLocation
            : DerivarPasta(icone, ambiente, arquivos, EditorCompacto);
    }

    public ProgramaInstalado Programa { get; }

    public string EditorCompacto { get; }

    /// <summary>Valor InstallLocation do registro (se a pasta ainda existe). Só ele recebe o selo F1.</summary>
    public string? InstallLocation { get; }

    /// <summary>Pasta do programa, só como referência ("o executável está dentro dela").</summary>
    public string? PastaDoPrograma { get; private set; }

    /// <summary>Quem monta a varredura troca a pasta por uma versão já filtrada (proteção, raízes, outros programas).</summary>
    internal void RestringirPastaDoPrograma(string? pasta) => PastaDoPrograma = pasta;

    private static bool DentroDeRaizConhecida(string pasta, AmbienteDoSistema ambiente) =>
        new[] { ambiente.ProgramFiles, ambiente.ProgramFilesX86, ambiente.ProgramData, ambiente.AppDataRoaming, ambiente.AppDataLocal }
            .Any(raiz => Comandos.EstaDentro(pasta, raiz));

    private static bool EhRaizDeDisco(string caminho) =>
        string.Equals(Path.GetPathRoot(caminho)?.TrimEnd('\\'), caminho.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>A pasta/chave é do próprio editor (mesmo que o nome do editor seja genérico).</summary>
    public bool EhEditor(string nome) =>
        EditorCompacto.Length > 0 && Normalizador.Compacto(Normalizador.TokensDoEditor(nome)) == EditorCompacto;

    public Casamento Casar(string nome)
    {
        var tokens = Normalizador.TokensDoNome(nome);
        if (tokens.Count == 0)
        {
            return Casamento.Nenhum;
        }

        var compacto = Normalizador.Compacto(tokens);
        if (NomesGenericos.EhGenerico(compacto))
        {
            return Casamento.Nenhum;
        }

        if (compacto == _nomeCompacto || compacto == _chaveCompacta || compacto == _exeCompacto)
        {
            return Casamento.Exato;
        }

        if (_nomeCompacto is not null && ContemSequencia(tokens, _tokens))
        {
            return Casamento.Contem;
        }

        if (EhEditor(nome) && !NomesGenericos.EhGenerico(EditorCompacto))
        {
            return Casamento.SoEditor;
        }

        var compartilhados = tokens.Count(t => _tokensSignificativos.Contains(t));
        return compartilhados >= 2 ? Casamento.Parcial : Casamento.Nenhum;
    }

    /// <summary>Nome genérico demais vira nulo: não serve para casar.</summary>
    private static string? ComoNome(string compacto) => NomesGenericos.EhGenerico(compacto) ? null : compacto;

    private static bool ContemSequencia(IReadOnlyList<string> texto, IReadOnlyList<string> sequencia)
    {
        if (sequencia.Count == 0 || sequencia.Count > texto.Count)
        {
            return false;
        }

        for (var i = 0; i <= texto.Count - sequencia.Count; i++)
        {
            var igual = true;
            for (var j = 0; j < sequencia.Count && igual; j++)
            {
                igual = texto[i + j] == sequencia[j];
            }

            if (igual)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Primeira pasta abaixo de Program Files/ProgramData/AppData que contém o executável.</summary>
    private static string? DerivarPasta(string? exe, AmbienteDoSistema ambiente, ISistemaDeArquivos arquivos, string editorCompacto)
    {
        if (exe is null || !Path.IsPathRooted(exe))
        {
            return null;
        }

        string[] raizes =
        [
            Path.Combine(ambiente.AppDataLocal, "Programs"), ambiente.ProgramFiles, ambiente.ProgramFilesX86,
            ambiente.ProgramData, ambiente.AppDataRoaming, ambiente.AppDataLocal,
        ];
        foreach (var raiz in raizes)
        {
            if (!Comandos.EstaDentro(exe, raiz))
            {
                continue;
            }

            var relativo = Path.GetFullPath(exe)[(Path.TrimEndingDirectorySeparator(Path.GetFullPath(raiz)).Length + 1)..];
            var partes = relativo.Split('\\');
            var pasta = Path.Combine(raiz, partes[0]);

            // Em "Editor\Programa", a primeira pasta é a do EDITOR (ou um nome genérico): desce mais um nível.
            var compacto = Normalizador.Compacto(Normalizador.TokensDoNome(partes[0]));
            var ehContenedor = (editorCompacto.Length > 0 && compacto == editorCompacto) || NomesGenericos.EstaNaLista(compacto);
            if (ehContenedor)
            {
                if (partes.Length < 3)
                {
                    return null;
                }

                pasta = Path.Combine(pasta, partes[1]);
            }

            return partes.Length < 2 || !arquivos.PastaExiste(pasta) ? null : pasta;
        }

        return null;
    }
}
