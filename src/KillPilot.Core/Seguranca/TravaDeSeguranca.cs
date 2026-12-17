namespace KillPilot.Core.Seguranca;

/// <summary>
/// Trava temporária: enquanto o resumo das regras de resíduos (docs/RESUMO-REGRAS.md) não for aprovado, o app
/// NÃO desliga a simulação fora do Windows Sandbox. A trava vive no Core (em <see cref="Quarentena.OperacoesDestrutivas"/>),
/// então nenhuma tela consegue contorná-la.
///
/// COMO REMOVER depois da aprovação: trocar <c>false</c> por <c>true</c> abaixo (uma linha) e ajustar o teste
/// <c>TravaDeSegurancaTests</c>; ou apagar esta classe e o uso dela em <c>OperacoesDestrutivas.ComExecutorReal</c>.
/// </summary>
public static class TravaDeSeguranca
{
    public static bool LiberadoForaDoSandbox { get; } = false;

    public const string Mensagem =
        "Remoção real bloqueada fora do Windows Sandbox até a aprovação das regras de resíduos. O app segue em modo simulação.";

    /// <summary>A simulação efetiva: o pedido, ou forçada pela trava.</summary>
    public static bool SimulacaoEfetiva(bool simulacaoPedida, bool noSandbox, bool escopoDeTeste) =>
        simulacaoPedida || (!LiberadoForaDoSandbox && !noSandbox && !escopoDeTeste);
}
