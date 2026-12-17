using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using KillPilot.Core.Seguranca;

namespace KillPilot.Tests;

/// <summary>A trava provisória: fora do Sandbox, a simulação não desliga (a não ser no escopo de teste). Nada aqui mexe no sistema.</summary>
public sealed class TravaDeSegurancaTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("kp-trava-").FullName;

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    private OperacoesDestrutivas Real(bool simulacao, bool escopo = false)
    {
        var opcoes = new OpcoesQuarentena { PastaDeDados = Path.Combine(_raiz, "dados"), ProtegerPastaDaQuarentena = false };
        var protecao = new ListaProtecao(AmbienteDoSistema.Atual());
        var manifesto = new GerenciadorManifesto(opcoes.ArquivoDoManifesto);
        var log = new LogDeOperacoes(opcoes.PastaDosLogs);
        return escopo
            ? OperacoesDestrutivas.ComExecutorRealEmEscopoDeTeste(protecao, manifesto, log, opcoes, simulacao)
            : OperacoesDestrutivas.ComExecutorReal(protecao, manifesto, log, opcoes, simulacao);
    }

    [Fact]
    public void Fora_do_Sandbox_pedir_simulacao_desligada_continua_em_simulacao()
    {
        Assert.SkipWhen(DeteccaoDeSandbox.EstaNoSandbox(), "no Sandbox a trava não se aplica");
        Assert.False(TravaDeSeguranca.LiberadoForaDoSandbox, "a trava foi liberada: atualize este teste (docs/RESUMO-REGRAS.md aprovado?)");

        var ops = Real(simulacao: false);

        Assert.True(ops.Simulacao);
        Assert.True(ops.SimulacaoForcadaPelaTrava);
    }

    [Fact]
    public void Fora_do_Sandbox_nada_e_movido_mesmo_pedindo_remocao_real()
    {
        Assert.SkipWhen(DeteccaoDeSandbox.EstaNoSandbox(), "no Sandbox a trava não se aplica");
        var pasta = Directory.CreateDirectory(Path.Combine(_raiz, "programa")).FullName;

        var r = Real(simulacao: false).MoverPastaParaQuarentena(pasta, "X", "F2");

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.True(Directory.Exists(pasta));
    }

    [Fact]
    public void Escopo_de_teste_nao_e_travado_mas_so_age_em_temp_e_KillPilotTeste()
    {
        var ops = Real(simulacao: false, escopo: true);
        Assert.False(ops.SimulacaoForcadaPelaTrava);
        Assert.False(ops.Simulacao);

        var forte = ops.MoverPastaParaQuarentena(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Qualquer"), "X", "F2");
        Assert.NotEqual(ResultadoTipo.Ok, forte.Tipo);

        var chave = ops.ApagarChaveParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\ProgramaReal"), "X", "R4");
        Assert.Equal(ResultadoTipo.Bloqueado, chave.Tipo);
    }

    [Fact]
    public void Escopo_de_teste_nao_toca_numa_pasta_comum_dentro_de_TEMP()
    {
        var comum = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pasta-comum-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var r = Real(simulacao: false, escopo: true).MoverPastaParaQuarentena(comum, "X", "F2");

            Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
            Assert.True(Directory.Exists(comum));
        }
        finally
        {
            Directory.Delete(comum, recursive: true);
        }
    }

    [Fact]
    public void Politica_pura_cobre_todas_as_combinacoes()
    {
        Assert.True(TravaDeSeguranca.SimulacaoEfetiva(true, noSandbox: true, escopoDeTeste: false));
        Assert.False(TravaDeSeguranca.SimulacaoEfetiva(false, noSandbox: true, escopoDeTeste: false));
        Assert.False(TravaDeSeguranca.SimulacaoEfetiva(false, noSandbox: false, escopoDeTeste: true));
        Assert.True(TravaDeSeguranca.SimulacaoEfetiva(false, noSandbox: false, escopoDeTeste: false)); // com a trava ligada
    }
}
