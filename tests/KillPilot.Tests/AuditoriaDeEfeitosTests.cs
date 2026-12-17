using System.Text.RegularExpressions;

namespace KillPilot.Tests;

/// <summary>
/// Guarda de arquitetura: varre o código-fonte e falha se uma API com efeito fora do app (apagar/mover, registro, processo,
/// ACL) aparecer em arquivo fora da lista abaixo. Cada arquivo permitido tem o motivo e, quando é destrutivo, a trava que o cobre.
/// </summary>
public sealed class AuditoriaDeEfeitosTests
{
    private static readonly Regex Efeitos = new(
        @"Directory\.(Delete|Move|CreateDirectory)|File\.(Delete|Move|Copy|WriteAllText|AppendAllText|Replace)|new FileStream|FileMode\.Create|"
        + @"DeleteSubKey|DeleteValue|CreateSubKey|\.SetValue\(|SetAccessControl|Process\.Start|\.Kill\(|InvokeMethod|CreateSymbolicLink",
        RegexOptions.Compiled);

    // arquivo (relativo a src/) → motivo
    private static readonly Dictionary<string, string> Permitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["KillPilot.Core/Quarentena/OperacoesDestrutivas.Executor.cs"] = "executor real: TODA remoção/restauração; só é chamado depois do teste de simulação (trava)",
        ["KillPilot.Core/Desinstalacao/LancadorDeProcessos.cs"] = "lançador do desinstalador oficial; só é chamado fora da simulação (DesinstaladorOficial)",
        ["KillPilot.Core/Restauracao/RestauracaoWmi.cs"] = "CreateRestorePoint; só é chamado fora da simulação (PontoDeRestauracao)",
        ["KillPilot.Core/Quarentena/Manifesto.cs"] = "grava o manifesto (metadados do próprio app) e o .bak; nunca toca em dados do usuário",
        ["KillPilot.Core/Quarentena/LogDeOperacoes.cs"] = "grava o log de texto (exigência do app)",
        ["KillPilot.Core/Configuracoes/ConfiguracoesDoApp.cs"] = "grava configuracoes.json (preferências do próprio app)",
        ["KillPilot.Core/Poc/VerificacaoDeRegistro.cs"] = "cria a chave KillPilotTeste*; trava interna: só com escopo de teste (internal, Debug/testes)",
        ["KillPilot.App/ViewModels/ProgramasViewModel.cs"] = "abre a pasta de instalação no Explorer (somente leitura)",
        ["KillPilot.App/CapturaWindow.xaml.cs"] = "modo --captura (só Debug) grava o JSON da resposta do diálogo",
        ["KillPilot.App/ModoSemJanela.cs"] = "modos --poc e --testar-ponto-restauracao gravam o JSON de resultado (só Debug)",
    };

    private static string RaizDoSrc()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "KillPilot.Core")))
        {
            dir = dir.Parent;
        }

        return dir is null ? throw new DirectoryNotFoundException("src/ não encontrado") : Path.Combine(dir.FullName, "src");
    }

    [Fact]
    public void Nenhuma_API_com_efeito_aparece_fora_dos_arquivos_auditados()
    {
        var src = RaizDoSrc();
        var fora = new List<string>();
        foreach (var arquivo in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, arquivo).Replace('\\', '/');
            if (rel.Contains("/obj/") || rel.Contains("/bin/"))
            {
                continue;
            }

            var achados = Efeitos.Matches(File.ReadAllText(arquivo)).Select(m => m.Value).Distinct().ToList();
            if (achados.Count > 0 && !Permitidos.ContainsKey(rel))
            {
                fora.Add($"{rel}: {string.Join(", ", achados)}");
            }
        }

        Assert.True(fora.Count == 0, "API com efeito fora da lista auditada:\n" + string.Join("\n", fora));
    }

    [Fact]
    public void So_o_executor_apaga_ou_move_dados_do_usuario()
    {
        var src = RaizDoSrc();
        var destrutivas = new Regex(@"Directory\.(Delete|Move)|File\.Delete|DeleteSubKey|DeleteValue|\.Kill\(", RegexOptions.Compiled);
        var fora = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(a => !a.Contains(@"\obj\") && !a.Contains(@"\bin\"))
            .Where(a => destrutivas.IsMatch(File.ReadAllText(a)))
            .Select(a => Path.GetRelativePath(src, a).Replace('\\', '/'))
            .Where(r => r != "KillPilot.Core/Quarentena/OperacoesDestrutivas.Executor.cs" && r != "KillPilot.Core/Configuracoes/ConfiguracoesDoApp.cs" && r != "KillPilot.Core/Quarentena/Manifesto.cs")
            .ToList();

        Assert.True(fora.Count == 0, "Operação destrutiva fora do executor: " + string.Join(", ", fora));
    }
}
