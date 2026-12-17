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
        new(instalados, new LogDeOperacoes(_logs)) { EsperaPelaRemocao = TimeSpan.FromSeconds(esperaSegundos) };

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
    public void Tempo_limite_encerra_o_job_e_avisa_sem_liberar_residuos()
    {
        var programa = Prog($"\"{Cmd}\" /c ping -n 30 127.0.0.1 >nul");

        var r = Criar(() => [programa]).Executar(programa, silencioso: false, limite: TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.True(r.TempoEsgotado);
        Assert.False(r.PodeProcurarResiduos);
        Assert.Contains("passou de", r.Mensagem);
    }

    [Fact]
    public void Desinstalador_inexistente_nao_inicia_nada()
    {
        var programa = Prog(@"""C:\nao\existe\un.exe""");

        var r = Criar(() => [programa]).Executar(programa, silencioso: false, limite: null, TestContext.Current.CancellationToken);

        Assert.False(r.Iniciou);
    }

    [Fact]
    public void Tempo_limite_encerra_o_processo()
    {
        var programa = Prog($"\"{Cmd}\" /c ping -n 20 127.0.0.1 > nul");

        var r = Criar(() => [programa]).Executar(programa, silencioso: false, limite: TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.True(r.TempoEsgotado);
        Assert.False(r.Removido);
    }
}
