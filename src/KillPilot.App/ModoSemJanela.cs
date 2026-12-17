using System.Security.Principal;
using System.Text.Json;
using KillPilot.Core.Poc;
using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Restauracao;

namespace KillPilot.App;

/// <summary>
/// Modos de verificação sem interface, usados pelo script scripts\host\verificar-host.ps1:
///   --poc --saida arquivo.json                      prova de conceito do registro (só chaves "KillPilotTeste")
///   --testar-ponto-restauracao --saida arquivo.json cria UM ponto de restauração
/// Não varrem nem removem programas. Gravam um JSON e saem (código 0 = rodou; 1 = PoC falhou).
/// </summary>
internal static class ModoSemJanela
{
#if DEBUG
    public const string ArgumentoPoc = "--poc";
#endif
    public const string ArgumentoSaida = "--saida";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Devolve o código de saída se um modo sem janela foi pedido; senão null.</summary>
    public static int? TentarExecutar(string[] args)
    {
        var saida = ValorDe(args, ArgumentoSaida);
        if (saida is null)
        {
            return null;
        }

#if DEBUG
        // A PoC (cria e apaga chaves KillPilotTeste) só existe na build Debug: a Release distribuída não a tem.
        if (Tem(args, ArgumentoPoc))
        {
            return Poc(saida);
        }
#endif

#if DEBUG
        if (Tem(args, App.ArgumentoTestarPontoRestauracao))
        {
            return Ponto(saida);
        }
#endif

        return null;
    }

#if DEBUG
    private static int Poc(string saida)
    {
        var opcoes = new OpcoesQuarentena { PastaDeDados = Path.Combine(new OpcoesQuarentena().PastaDeDados, "poc") };
        var operacoes = OperacoesDestrutivas.ComExecutorRealEmEscopoDeTeste(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs),
            opcoes,
            simulacao: false);

        var relatorio = new VerificacaoDeRegistro(operacoes).Executar();
        Gravar(saida, new
        {
            modo = "poc",
            quando = DateTime.Now,
            elevado = Elevado(),
            passou = relatorio.Passou,
            passos = relatorio.Passos.Select(p => new { p.Descricao, p.Esperado, p.Obtido, p.Passou, p.Detalhe }),
        });
        return relatorio.Passou ? 0 : 1;
    }
#endif

#if DEBUG
    private static int Ponto(string saida)
    {
        var log = new LogDeOperacoes(new OpcoesQuarentena().PastaDosLogs);
        log.Info("Modo --testar-ponto-restauracao sem janela.");
        var r = PontoDeRestauracao.ParaVerificacaoDoHost(new RestauracaoWmi(), log).Criar("KillPilot: teste do ponto de restauração");
        Gravar(saida, new
        {
            modo = "ponto-de-restauracao",
            quando = DateTime.Now,
            elevado = Elevado(),
            resultado = r.Tipo.ToString(),
            r.Mensagem,
            codigoDoWindows = r.CodigoDoWindows,
            sequencia = r.Sequencia,
            ultimoPontoEm = r.UltimoPontoEm,
        });
        return 0;
    }
#endif

    private static void Gravar(string arquivo, object conteudo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        File.WriteAllText(arquivo, JsonSerializer.Serialize(conteudo, Json));
    }

    private static bool Elevado()
    {
        using var identidade = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool Tem(string[] args, string nome) => args.Any(a => string.Equals(a, nome, StringComparison.OrdinalIgnoreCase));

    private static string? ValorDe(string[] args, string nome)
    {
        var i = Array.FindIndex(args, a => string.Equals(a, nome, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
