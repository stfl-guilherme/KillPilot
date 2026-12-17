using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>Lançada quando alguém chama um executor que não podia ser chamado. Não é capturada pela classe.</summary>
internal sealed class ExecutorChamadoIndevidamenteException(string chamada)
    : Exception($"O executor destrutivo foi chamado, mas não podia: {chamada}");

/// <summary>
/// Executor falso: NÃO altera nada. Registra cada chamada e, por padrão, falha o teste na hora
/// (lançando <see cref="ExecutorChamadoIndevidamenteException"/>). É o que garante que caminhos
/// reais do sistema são bloqueados pela lista de proteção sem depender do modo simulação.
/// </summary>
internal sealed class ExecutorFalso : IExecutorDestrutivo
{
    public List<string> Chamadas { get; } = [];

    private void Chamou(string chamada)
    {
        Chamadas.Add(chamada);
        throw new ExecutorChamadoIndevidamenteException(chamada);
    }

    public void CriarPasta(string caminho) => Chamou($"CriarPasta({caminho})");

    public void ProtegerPastaDeDados(string caminho) => Chamou($"ProtegerPastaDeDados({caminho})");
    public void CriarPastaDaQuarentena(string caminho, bool protegida) => Chamou($"CriarPastaDaQuarentena({caminho})");

    public void MoverPasta(string origem, string destino) => Chamou($"MoverPasta({origem} -> {destino})");

    public void ApagarPastaRecursiva(string caminho) => Chamou($"ApagarPastaRecursiva({caminho})");

    public void ApagarPastaSeVazia(string? caminho) => Chamou($"ApagarPastaSeVazia({caminho})");

    public void ApagarArquivo(string caminho) => Chamou($"ApagarArquivo({caminho})");

    public (int Codigo, string Saida) ExportarChave(string nomeDaChave, string arquivoReg, VisaoRegistro visao)
    {
        Chamou($"ExportarChave({nomeDaChave})");
        return default;
    }

    public (int Codigo, string Saida) ImportarChave(string arquivoReg, VisaoRegistro visao)
    {
        Chamou($"ImportarChave({arquivoReg})");
        return default;
    }

    public void ApagarArvoreDeChave(RaizRegistro raiz, VisaoRegistro visao, string caminho) => Chamou($"ApagarArvoreDeChave({raiz}\\{caminho})");

    public void ApagarValor(RaizRegistro raiz, VisaoRegistro visao, string caminho, string nome) => Chamou($"ApagarValor({raiz}\\{caminho} [{nome}])");

    public void DefinirValor(RaizRegistro raiz, VisaoRegistro visao, string caminho, string nome, object dado, RegistryValueKind tipo) =>
        Chamou($"DefinirValor({raiz}\\{caminho} [{nome}])");
}
