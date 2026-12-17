using Microsoft.Win32;
using KillPilot.Core.Protecao;

namespace KillPilot.Core.Residuos;

/// <summary>Uma entrada dentro de uma pasta, para procurar arquivos de usuário.</summary>
public readonly record struct EntradaDeDisco(string Nome, bool EhPasta);

/// <summary>Um valor de registro lido.</summary>
public sealed record ValorDeRegistro(string Nome, RegistryValueKind Tipo, object? Dado);

/// <summary>O que a varredura precisa saber do disco. Separado para poder testar sem disco.</summary>
public interface ISistemaDeArquivos
{
    bool PastaExiste(string caminho);

    bool ArquivoExiste(string caminho);

    /// <summary>Subpastas diretas, sem seguir junções nem links simbólicos.</summary>
    IReadOnlyList<string> Subpastas(string pasta);

    /// <summary>Soma dos arquivos da pasta, ou <c>null</c> se não der para calcular.</summary>
    long? TamanhoDaPasta(string pasta, CancellationToken cancelamento);

    /// <summary>Entradas até <paramref name="profundidade"/> níveis, no máximo <paramref name="maximo"/>.</summary>
    IReadOnlyList<EntradaDeDisco> Entradas(string pasta, int profundidade, int maximo);
}

/// <summary>O que a varredura precisa saber do registro. Somente leitura.</summary>
public interface IRegistro
{
    bool ChaveExiste(RaizRegistro raiz, VisaoRegistro visao, string caminho);

    IReadOnlyList<string> Subchaves(RaizRegistro raiz, VisaoRegistro visao, string caminho);

    IReadOnlyList<ValorDeRegistro> Valores(RaizRegistro raiz, VisaoRegistro visao, string caminho);
}
