using KillPilot.Core.Desinstalacao;
using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;

namespace KillPilot.Tests;

public sealed class DesinstaladorOficialTests : IDisposable
{
    private static readonly string Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
    private readonly string _logs = Directory.CreateTempSubdirectory("killpilot-des-").FullName;

    public void Dispose() => Directory.Delete(_logs, recursive: true);

    private static ProgramaInstalado Prog(string? comando, string? silencioso = null, string chave = "Teste") => new(
        chave, "Programa Teste", "Editor", "1.0", null, null, null, comando, silencioso, null, OrigemRegistro.MaquinaPrograma64, @"HKLM\...\" + chave);

    private DesinstaladorOficial Criar(Func<IReadOnlyList<ProgramaInstalado>> instalados, int esperaSegundos = 1) =>
        new(instalados, new LogDeOperacoes(_logs), new LancadorReal(), simulacao: false) { EsperaPelaRemocao = TimeSpan.FromSeconds(esperaSegundos) };

    private DesinstaladorOficial CriarCom(Func<IReadOnlyList<ProgramaInstalado>> instalados, ILancadorDeProcessos lancador, bool simulacao = false) =>
        new(instalados, new LogDeOperacoes(_logs), lancador, simulacao) { EsperaPelaRemocao = TimeSpan.FromMilliseconds(300) };

    // ------------------------------------------------------------ montar o comando

    [Theory]
    [InlineData("\"C:\\Program Files\\VLC\\uninstall.exe\" /S", "C:\\Program Files\\VLC\\uninstall.exe", "/S")]
    [InlineData("C:\\Program Files\\7-Zip\\Uninstall.exe", "C:\\Program Files\\7-Zip\\Uninstall.exe", "")]
    [InlineData("C:\\Users\\x\\AppData\\Local\\Discord\\Update.exe --uninstall", "C:\\Users\\x\\AppData\\Local\\Discord\\Update.exe", "--uninstall")]
    [InlineData("MsiExec.exe /X{ABC}", "MsiExec.exe", "/X{ABC}")]
    public void Separa_executavel_e_argumentos(string texto, string exe, string args)
    {
        var c = ComandoDeDesinstalacao.Separar(texto)!;

        Assert.Equal((exe, args), (c.Executavel, c.Argumentos));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("sem executavel aqui")]
    [InlineData("\"sem fecha aspas")]
    public void Texto_sem_executavel_nao_vira_comando(string texto) => Assert.Null(ComandoDeDesinstalacao.Separar(texto));

    [Fact]
    public void Msi_com_I_vira_X_para_desinstalar()
    {
        var c = ComandoDeDesinstalacao.Montar(Prog("MsiExec.exe /I{23170F69-40C1-2702-2606-000001000000}"), silencioso: false)!;

        Assert.Equal("/X{23170F69-40C1-2702-2606-000001000000}", c.Argumentos);
    }

    [Fact]
    public void Msi_silencioso_acrescenta_qn_e_norestart_sem_duplicar()
    {
        var c = ComandoDeDesinstalacao.Montar(Prog("MsiExec.exe /I{ABC}"), silencioso: true)!;
        Assert.Equal("/X{ABC} /qn /norestart", c.Argumentos);

        var j = ComandoDeDesinstalacao.Montar(Prog("MsiExec.exe /X{ABC} /qn"), silencioso: true)!;
        Assert.Equal("/X{ABC} /qn", j.Argumentos);
    }

    [Fact]
    public void Silencioso_prefere_o_comando_declarado_pelo_programa()
    {
        var c = ComandoDeDesinstalacao.Montar(Prog("\"C:\\x\\un.exe\"", "\"C:\\x\\un.exe\" /S /quiet"), silencioso: true)!;

        Assert.Equal("/S /quiet", c.Argumentos);
    }

    [Fact]
    public void Silencioso_sem_como_fazer_devolve_null_em_vez_de_chutar()
    {
        Assert.Null(ComandoDeDesinstalacao.Montar(Prog("\"C:\\x\\un.exe\""), silencioso: true));
        Assert.NotNull(ComandoDeDesinstalacao.Montar(Prog("\"C:\\x\\un.exe\""), silencioso: false));
    }

    // ------------------------------------------------------------ executar (só cmd.exe, inofensivo)

    [Fact]
    public void Quando_a_entrada_some_o_programa_esta_removido()
    {
        var r = Criar(() => []).Executar(Prog($"\"{Cmd}\" /c exit 0"), silencioso: false, limite: TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(r.Removido);
        Assert.Equal(0, r.CodigoDeSaida);
    }

    [Fact]
    public void Quando_a_entrada_continua_o_programa_ainda_esta_instalado()
    {
        var programa = Prog($"\"{Cmd}\" /c exit 5");

        var r = Criar(() => [programa], esperaSegundos: 1).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.False(r.Removido);
        Assert.Equal(5, r.CodigoDeSaida);
        Assert.Contains("a entrada", r.Mensagem);
        Assert.True(r.PodeProcurarResiduos); // entrada ficou, mas o executável sumiu: dá para procurar resíduos
    }

    [Fact]
    public void Chave_e_executavel_ainda_presentes_nao_e_concluida_e_nao_libera_residuos()
    {
        var programa = Prog($"\"{Cmd}\" /c exit 0") with { IconeExibicao = Cmd }; // o "executável do programa" (cmd.exe) continua lá

        var r = Criar(() => [programa], esperaSegundos: 1).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.False(r.Removido);
        Assert.False(r.PodeProcurarResiduos);
        Assert.Contains(ResultadoDesinstalador.AvisoNaoConcluida, r.Mensagem);
    }

    [Fact]
    public void Espera_a_arvore_inteira_de_processos_do_job()
    {
        // O processo principal sai na hora; um filho (start /b) continua ~3 s. O Executar só pode voltar depois do filho.
        var programa = Prog($"\"{Cmd}\" /c start /b \"\" \"{Cmd}\" /c ping -n 4 127.0.0.1 >nul");
        var relogio = System.Diagnostics.Stopwatch.StartNew();

        var r = Criar(() => [], esperaSegundos: 1).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

        Assert.True(r.Iniciou);
        Assert.True(relogio.Elapsed >= TimeSpan.FromSeconds(2), $"voltou cedo demais: {relogio.Elapsed}");
    }

    [Fact]
    public void Tempo_limite_sem_resposta_para_de_esperar_e_nao_libera_residuos()
    {
        var programa = Prog($"\"{Cmd}\" /c ping -n 8 127.0.0.1 >nul");

        var r = Criar(() => [programa]).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        Assert.True(r.TempoEsgotado);
        Assert.False(r.PodeProcurarResiduos);
        Assert.Contains("Parou de esperar", r.Mensagem);
    }

    [Fact]
    public void Tempo_limite_mostra_os_processos_e_NAO_encerra_nenhum()
    {
        var programa = Prog($"\"{Cmd}\" /c ping -n 12 127.0.0.1 >nul");
        IReadOnlyList<ProcessoNoJob>? vistos = null;

        var r = Criar(() => [programa]).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken,
            esperarMais: ativos => { vistos = ativos; return false; });

        Assert.True(r.TempoEsgotado);
        Assert.NotNull(vistos);
        Assert.NotEmpty(vistos!);
        Assert.All(vistos!, p => Assert.False(string.IsNullOrEmpty(p.Nome)));
        // Depois de "parar de esperar" e de o job ser fechado, os processos CONTINUAM vivos (nada foi morto).
        var vivos = vistos!.Where(p => EstaVivo(p.Id)).ToList();
        try
        {
            Assert.NotEmpty(vivos);
        }
        finally
        {
            foreach (var p in vistos!)
            {
                Matar(p.Id);
            }
        }
    }

    [Fact]
    public void Job_nao_tem_KILL_ON_JOB_CLOSE_nem_nenhum_limite()
    {
        using var processo = (LancadorReal.ProcessoReal)new LancadorReal().Iniciar(Cmd, "/c ping -n 6 127.0.0.1 >nul");
        var ids = processo.ProcessosAtivos().Select(p => p.Id).ToList();
        try
        {
            Assert.Equal(0u, processo.FlagsDeLimiteDoJob); // 0x2000 (KILL_ON_JOB_CLOSE) desligado, e nenhum outro limite
        }
        finally
        {
            ids.ForEach(Matar);
        }
    }

    [Fact]
    public void Em_simulacao_o_desinstalador_oficial_nao_e_lancado()
    {
        var programa = Prog($"\"{Cmd}\" /c exit 0");
        var lancador = new LancadorQueFalha();

        var r = CriarCom(() => [programa], lancador, simulacao: true).Executar(programa, silencioso: false, limite: null, TestContext.Current.CancellationToken);

        Assert.True(r.Simulado);
        Assert.False(r.Iniciou);
        Assert.Equal(0, lancador.Chamadas);
    }

    [Fact]
    public void Em_simulacao_o_ponto_de_restauracao_nao_e_criado_nem_consultado()
    {
        var sistema = new RestauracaoQueFalha();
        var ponto = new KillPilot.Core.Restauracao.PontoDeRestauracao(sistema, new LogDeOperacoes(_logs), simulacao: true);

        var r = ponto.Criar("teste");

        Assert.Equal(KillPilot.Core.Restauracao.ResultadoPontoTipo.Simulado, r.Tipo);
        Assert.Equal(0, sistema.Chamadas);
    }

    [Fact]
    public void Fluxo_com_simulacao_pedida_nao_lanca_processo_nem_cria_ponto()
    {
        var lancador = new LancadorQueFalha();
        var sistema = new RestauracaoQueFalha();
        var fluxo = FluxoDeDesinstalacao.CriarCom(simulacaoPedida: true, lancador, sistema);
        var programa = Prog($"\"{Cmd}\" /c exit 0");

        var ponto = fluxo.CriarPonto(programa);
        var r = fluxo.Remover(programa, silencioso: false, TestContext.Current.CancellationToken);

        Assert.Equal(KillPilot.Core.Restauracao.ResultadoPontoTipo.Simulado, ponto.Tipo);
        Assert.True(r.Simulado);
        Assert.Equal(0, lancador.Chamadas);
        Assert.Equal(0, sistema.Chamadas);
    }

    [Fact]
    public void Fluxo_fora_do_Sandbox_mesmo_pedindo_simulacao_desligada_continua_sem_lancar_nem_criar_ponto()
    {
        Assert.SkipWhen(AmbienteDeTeste.EstaNoSandbox(), "No Sandbox a trava libera a remoção real: este teste vale só fora dele.");
        var lancador = new LancadorQueFalha();
        var sistema = new RestauracaoQueFalha();
        var fluxo = FluxoDeDesinstalacao.CriarCom(simulacaoPedida: false, lancador, sistema); // a trava deve forçar a simulação
        var programa = Prog($"\"{Cmd}\" /c exit 0");

        var ponto = fluxo.CriarPonto(programa);
        var r = fluxo.Remover(programa, silencioso: false, TestContext.Current.CancellationToken);

        Assert.True(fluxo.Operacoes.SimulacaoForcadaPelaTrava);
        Assert.Equal(KillPilot.Core.Restauracao.ResultadoPontoTipo.Simulado, ponto.Tipo);
        Assert.True(r.Simulado);
        Assert.Equal(0, lancador.Chamadas);
        Assert.Equal(0, sistema.Chamadas);
    }

    [Fact]
    public void Navegador_deixado_no_job_nao_faz_esperar_para_sempre_nem_e_encerrado()
    {
        var programa = Prog($"\"{Cmd}\"");
        var navegador = new ProcessoFalso { Terminou = true, Ativos = [new ProcessoNoJob(10, "msedge", @"C:\Edge\msedge.exe")] };

        var r = CriarCom(() => [], new LancadorFalso(navegador)).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(r.Iniciou);
        Assert.False(r.TempoEsgotado);
        Assert.True(r.Removido);
    }

    [Fact]
    public void Esperar_mais_reinicia_o_prazo_e_parar_de_esperar_encerra_o_fluxo()
    {
        var programa = Prog($"\"{Cmd}\"");
        var preso = new ProcessoFalso { Terminou = false, Ativos = [new ProcessoNoJob(11, "setup", @"C:\Temp\setup.exe")] };
        var perguntas = 0;

        var r = CriarCom(() => [programa], new LancadorFalso(preso)).Executar(programa, silencioso: false, limite: TimeSpan.FromMilliseconds(200),
            TestContext.Current.CancellationToken, esperarMais: ativos => { perguntas++; Assert.Equal("setup", ativos[0].Nome); return perguntas < 3; });

        Assert.Equal(3, perguntas);
        Assert.True(r.TempoEsgotado);
        Assert.False(r.PodeProcurarResiduos);
    }

    // ------------------------------------------------------------ apoio

    private static bool EstaVivo(int id)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(id);
            return !p.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void Matar(int id)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(id); // só os processos do próprio teste (ping/cmd)
            p.Kill();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    private sealed class LancadorQueFalha : ILancadorDeProcessos
    {
        public int Chamadas { get; private set; }

        public IProcessoLancado Iniciar(string executavel, string argumentos)
        {
            Chamadas++;
            throw new InvalidOperationException("O lançador não podia ser chamado.");
        }
    }

    private sealed class RestauracaoQueFalha : KillPilot.Core.Restauracao.IRestauracaoDoSistema
    {
        public int Chamadas { get; private set; }

        public IReadOnlyList<KillPilot.Core.Restauracao.PontoExistente> Listar() { Chamadas++; throw new InvalidOperationException(); }

        public uint Criar(string descricao) { Chamadas++; throw new InvalidOperationException(); }

        public TimeSpan LimiteDeFrequencia() { Chamadas++; throw new InvalidOperationException(); }
    }

    private sealed class ProcessoFalso : IProcessoLancado
    {
        public bool Terminou { get; set; }

        public int? CodigoDeSaida => 0;

        public IReadOnlyList<ProcessoNoJob> Ativos { get; set; } = [];

        public IReadOnlyList<ProcessoNoJob> ProcessosAtivos() => Ativos;

        public void Dispose()
        {
        }
    }

    private sealed class LancadorFalso(ProcessoFalso processo) : ILancadorDeProcessos
    {
        public IProcessoLancado Iniciar(string executavel, string argumentos) => processo;
    }
    [Fact]
    public void Desinstalador_inexistente_nao_inicia_nada()
    {
        var programa = Prog(@"""C:\nao\existe\un.exe""");

        var r = Criar(() => [programa]).Executar(programa, silencioso: false, limite: null, TestContext.Current.CancellationToken);

        Assert.False(r.Iniciou);
    }

}
