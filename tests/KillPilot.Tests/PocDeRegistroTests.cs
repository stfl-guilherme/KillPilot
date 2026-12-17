using KillPilot.Core.Poc;
using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>
/// A PoC com o executor REAL, só em HKCU e com um nome único "KillPilotTeste-*" (o HKLM exige administrador e
/// roda no scripts\host\verificar-host.ps1). Pula se estiver elevado fora do Sandbox.
/// </summary>
public sealed class PocDeRegistroTests : IDisposable
{
    private readonly string _raiz;
    private readonly string _nome = $"KillPilotTeste-{Guid.NewGuid():N}";

    public PocDeRegistroTests()
    {
        AmbienteDeTeste.PularSeElevadoForaDoSandbox();
        _raiz = Directory.CreateTempSubdirectory("killpilot-poc-").FullName;
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\{_nome}", throwOnMissingSubKey: false);
        if (_raiz is not null)
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    [Fact]
    public void Poc_cria_confere_apaga_restaura_e_nao_deixa_nada()
    {
        var opcoes = new OpcoesQuarentena
        {
            PastaDeDados = Path.Combine(_raiz, "dados"),
            PastaDaQuarentenaNoVolume = _ => Path.Combine(_raiz, "q"),
            ProtegerPastaDaQuarentena = false,
        };
        var ops = OperacoesDestrutivas.ComExecutorReal(
            new ListaProtecao(AmbienteDoSistema.Atual()), new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, simulacao: false, escopoDeTeste: true);

        var relatorio = new VerificacaoDeRegistro(ops, _nome, incluirHklm: false).Executar();

        Assert.True(relatorio.Passou, string.Join("\n", relatorio.Passos.Where(p => !p.Passou).Select(p => $"{p.Descricao} ({p.Detalhe})")));
        Assert.Null(Registry.CurrentUser.OpenSubKey($@"Software\{_nome}"));
        // O backup .reg do item restaurado fica (histórico); o da remoção final foi apagado definitivamente.
        Assert.Single(Directory.EnumerateFiles(opcoes.PastaDosBackupsReg));
    }
}
