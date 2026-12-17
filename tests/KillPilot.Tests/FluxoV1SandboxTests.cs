using System.Diagnostics;
using KillPilot.Core.Desinstalacao;
using KillPilot.Core.Programas;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using KillPilot.Core.Seguranca;

namespace KillPilot.Tests;

/// <summary>
/// Teste de ponta a ponta da V1 (critério de pronto): remove 7-Zip, VLC, Notepad++ e Discord de verdade, confere a
/// quarentena, restaura um item e confere que um programa restaurado abre.
///
/// SÓ roda com a detecção POSITIVA do Windows Sandbox (usuário WDAGUtilityAccount + firmware Hyper-V). No PC do usuário
/// ele é pulado com "requer o Windows Sandbox". Usa o Core (FluxoDeDesinstalacao e OperacoesDestrutivas); não existe
/// modo de remoção sem janela no app distribuído. Sem nenhum contorno: simulação desligada e trava normal (no Sandbox
/// ela não se aplica porque a detecção é positiva).
/// </summary>
public sealed class FluxoV1SandboxTests
{
    private static readonly string[] Programas = ["7-Zip", "VLC", "Notepad++", "Discord"];

    private static void Escrever(string texto) => TestContext.Current.SendDiagnosticMessage(texto);

    private static ProgramaInstalado Achar(string trecho) =>
        new LeitorProgramas().Listar().FirstOrDefault(p => p.Nome.Contains(trecho, StringComparison.OrdinalIgnoreCase))
        ?? throw new Xunit.Sdk.XunitException($"{trecho} não está instalado no Sandbox (o preparar-no-sandbox.ps1 deveria ter instalado).");

    [Fact]
    [Trait("Categoria", "V1Sandbox")]
    public void V1_completa_remove_4_programas_confere_quarentena_e_restaura()
    {
        Assert.SkipUnless(DeteccaoDeSandbox.EstaNoSandbox(), "requer o Windows Sandbox");
        var ct = TestContext.Current.CancellationToken;

        // ---------------------------------------------------------- A) quarentena + restauração de um programa que ABRE
        // (antes de desinstalar: depois da desinstalação oficial o programa não existe mais para abrir).
        var notepad = Achar("Notepad++");
        var pasta = notepad.LocalInstalacao ?? throw new Xunit.Sdk.XunitException("Notepad++ sem InstallLocation.");
        var exe = Path.Combine(pasta, "notepad++.exe");
        Assert.True(File.Exists(exe), $"não achei {exe}");

        var ops = OperacoesDestrutivas.Criar(simulacao: false);
        Assert.False(ops.Simulacao, "no Sandbox a simulação pedida como desligada tem de valer");
        Assert.False(ops.SimulacaoForcadaPelaTrava);

        var mover = ops.MoverPastaParaQuarentena(pasta, notepad.Nome, "F1");
        Assert.Equal(ResultadoTipo.Ok, mover.Tipo);
        Assert.False(Directory.Exists(pasta), "a pasta do Notepad++ deveria ter ido para a quarentena");
        Escrever($"A) Notepad++ movido para a quarentena: {mover.Item!.CaminhoNaQuarentena}");

        var restaurar = ops.Restaurar(mover.Item!.Id);
        Assert.Equal(ResultadoTipo.Ok, restaurar.Tipo);
        Assert.True(File.Exists(exe), "o executável do Notepad++ deveria ter voltado");
        using (var processo = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })!)
        {
            Thread.Sleep(4000);
            Assert.False(processo.HasExited, "o Notepad++ restaurado deveria abrir e continuar rodando");
            processo.Kill(entireProcessTree: true);
        }

        Escrever("A) Notepad++ restaurado e aberto com sucesso.");

        // ---------------------------------------------------------- B) remover os 4 programas e mandar os resíduos marcados para a quarentena
        var movidos = new List<(string Programa, Residuo Residuo, ResultadoOperacao Resultado)>();
        foreach (var trecho in Programas)
        {
            var programa = Achar(trecho);
            var fluxo = FluxoDeDesinstalacao.Criar(simulacaoPedida: false);
            Assert.False(fluxo.Operacoes.Simulacao);

            // Instaladores MSI aceitam o modo silencioso derivado (/X{GUID} /qn). Discord (Squirrel) já traz o "--uninstall -s" no comando.
            var silencioso = programa.ComandoDesinstalar?.Contains("msiexec", StringComparison.OrdinalIgnoreCase) == true;
            var r = fluxo.Remover(programa, silencioso, ct);
            Escrever($"B) {programa.Nome}: {r.Mensagem}");
            Assert.True(r.Removido, $"{programa.Nome} deveria ter sido removido: {r.Mensagem}");
            Assert.True(r.PodeProcurarResiduos);

            var residuos = fluxo.ProcurarResiduos(programa, ct);
            var marcados = residuos.Where(x => x.MarcadoPorPadrao).ToList();
            Escrever($"B) {programa.Nome}: {residuos.Count} resíduo(s), {marcados.Count} marcado(s) por padrão");

            foreach (var (residuo, resultado) in fluxo.MoverParaQuarentena(programa, marcados))
            {
                Assert.True(resultado.Tipo == ResultadoTipo.Ok, $"{programa.Nome}: {residuo.Caminho} -> {resultado.Tipo}: {resultado.Mensagem}");
                movidos.Add((programa.Nome, residuo, resultado));
            }
        }

        // ---------------------------------------------------------- C) conferir a quarentena
        var manifesto = new GerenciadorManifesto(new OpcoesQuarentena().ArquivoDoManifesto);
        foreach (var (programa, _, resultado) in movidos)
        {
            var noManifesto = manifesto.Obter(resultado.Item!.Id);
            Assert.True(noManifesto?.Estado == EstadoItem.EmQuarentena, $"{programa}: item {resultado.Item.Id:N} não está EmQuarentena no manifesto");
        }

        foreach (var (programa, residuo, _) in movidos.Where(m => m.Residuo.Tipo == TipoResiduo.Pasta))
        {
            Assert.False(Directory.Exists(residuo.Caminho), $"{programa}: {residuo.Caminho} ainda existe depois de ir para a quarentena");
        }

        // ---------------------------------------------------------- D) restaurar um resíduo e conferir
        var alvo = movidos.FirstOrDefault(m => m.Residuo.Tipo == TipoResiduo.Pasta);
        if (alvo.Residuo is null)
        {
            alvo = movidos.FirstOrDefault();
        }

        Assert.NotNull(alvo.Residuo);
        var volta = OperacoesDestrutivas.Criar(simulacao: false).Restaurar(alvo.Resultado.Item!.Id);
        Assert.Equal(ResultadoTipo.Ok, volta.Tipo);
        if (alvo.Residuo.Tipo == TipoResiduo.Pasta)
        {
            Assert.True(Directory.Exists(alvo.Residuo.Caminho), "a pasta restaurada deveria existir de novo");
        }

        Escrever($"D) restaurado: {alvo.Programa} -> {alvo.Residuo.Caminho}");
    }
}
