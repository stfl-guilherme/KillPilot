using KillPilot.Core.Protecao;

namespace KillPilot.Core.Residuos;

public enum SeloResiduo
{
    /// <summary>Evidência forte e sem dados do usuário. Já vem marcado.</summary>
    Seguro,

    /// <summary>Quase certamente do programa, mas pode guardar configurações. Não vem marcado.</summary>
    Provavel,

    /// <summary>Evidência fraca ou item possivelmente compartilhado. Não vem marcado.</summary>
    Verificar,
}

public enum TipoResiduo
{
    Pasta,
    ChaveRegistro,
    ValorRegistro,
}

/// <summary>Uma chave de registro (ou a chave que guarda um valor).</summary>
public sealed record ChaveRegistroRef(RaizRegistro Raiz, VisaoRegistro Visao, string Caminho)
{
    /// <summary>Texto para mostrar: <c>HKLM\SOFTWARE\WOW6432Node\Foo</c>.</summary>
    public string Exibicao => ListaProtecao.CaminhoLogico(Raiz, Visao, Caminho) ?? Caminho;
}

/// <summary>Um item que sobrou de um programa.</summary>
/// <param name="Caminho">Pasta, ou texto da chave de registro.</param>
/// <param name="Regra">Código da regra de docs/RESIDUOS.md (F1, R8...).</param>
/// <param name="Motivo">Explicação curta para o usuário.</param>
public sealed record Residuo(
    TipoResiduo Tipo,
    string Caminho,
    SeloResiduo Selo,
    string Regra,
    string Motivo,
    long? TamanhoBytes = null,
    ChaveRegistroRef? Chave = null,
    string? NomeValor = null)
{
    /// <summary>Só os Seguros vêm marcados.</summary>
    public bool MarcadoPorPadrao => Selo == SeloResiduo.Seguro;

    public bool EhArquivoOuPasta => Tipo == TipoResiduo.Pasta;
}
