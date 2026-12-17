using KillPilot.Core.Quarentena;
using KillPilot.Core.Restauracao;

namespace KillPilot.Tests;

public sealed class PontoDeRestauracaoTests : IDisposable
{
    private readonly string _pastaLog = Directory.CreateTempSubdirectory("killpilot-pr-").FullName;

    public void Dispose() => Directory.Delete(_pastaLog, recursive: true);

    private sealed class SistemaFalso : IRestauracaoDoSistema
    {
        public List<PontoExistente> Pontos { get; } = [];

        public uint CodigoAoCriar { get; set; }

        public bool CriaDeVerdade { get; set; } = true;

        public Exception? ErroAoCriar { get; set; }

        public Exception? ErroAoListar { get; set; }

        public TimeSpan Limite { get; set; } = TimeSpan.FromHours(24);

        public int ChamadasDeCriar { get; private set; }

        public IReadOnlyList<PontoExistente> Listar() => ErroAoListar is null ? [.. Pontos] : throw ErroAoListar;

        public uint Criar(string descricao)
        {
            ChamadasDeCriar++;
            if (ErroAoCriar is not null)
            {
                throw ErroAoCriar;
            }

            if (CodigoAoCriar == 0 && CriaDeVerdade)
            {
                Pontos.Add(new PontoExistente((uint)(Pontos.Count + 100), DateTime.Now, descricao));
            }

            return CodigoAoCriar;
        }

        public TimeSpan LimiteDeFrequencia() => Limite;
    }

    private PontoDeRestauracao Criar(SistemaFalso sistema) => PontoDeRestauracao.ParaVerificacaoDoHost(sistema, new LogDeOperacoes(_pastaLog));

    [Fact]
    public void Sucesso_so_e_declarado_quando_o_ponto_novo_aparece()
    {
        var sistema = new SistemaFalso();

        var r = Criar(sistema).Criar("KillPilot: teste");

        Assert.Equal(ResultadoPontoTipo.Criado, r.Tipo);
        Assert.NotNull(r.Sequencia);
        Assert.Contains("KillPilot: teste", r.Mensagem);
    }

    [Fact]
    public void Protecao_desligada_e_reconhecida_pelo_codigo_1058()
    {
        var sistema = new SistemaFalso { CodigoAoCriar = PontoDeRestauracao.ErroServicoDesligado };

        var r = Criar(sistema).Criar("x");

        Assert.Equal(ResultadoPontoTipo.ProtecaoDesligada, r.Tipo);
        Assert.Equal(1058u, r.CodigoDoWindows);
    }

    [Fact]
    public void Limite_de_frequencia_codigo_zero_sem_ponto_novo_e_ponto_recente()
    {
        var recente = DateTime.Now.AddHours(-3);
        var sistema = new SistemaFalso { CriaDeVerdade = false };
        sistema.Pontos.Add(new PontoExistente(5, recente, "Instalação"));

        var r = Criar(sistema).Criar("x");

        Assert.Equal(ResultadoPontoTipo.LimiteDeFrequencia, r.Tipo);
        Assert.Equal(recente, r.UltimoPontoEm);
        Assert.Contains(recente.ToString("dd/MM/yyyy HH:mm"), r.Mensagem);
    }

    [Fact]
    public void Limite_de_frequencia_usa_o_limite_configurado_no_sistema()
    {
        var sistema = new SistemaFalso { CriaDeVerdade = false, Limite = TimeSpan.FromMinutes(30) };
        sistema.Pontos.Add(new PontoExistente(5, DateTime.Now.AddHours(-3), "Instalação"));

        // 3 h > 30 min: o limite não explica a ausência do ponto, então NÃO chutamos "frequência".
        Assert.Equal(ResultadoPontoTipo.Falhou, Criar(sistema).Criar("x").Tipo);
    }

    [Fact]
    public void Codigo_zero_sem_ponto_novo_e_sem_ponto_recente_nao_e_chutado()
    {
        var r = Criar(new SistemaFalso { CriaDeVerdade = false }).Criar("x");

        Assert.Equal(ResultadoPontoTipo.Falhou, r.Tipo);
        Assert.Null(r.UltimoPontoEm);
        Assert.Contains("Proteção do Sistema pode estar desligada", r.Mensagem);
    }

    [Fact]
    public void Outro_codigo_de_erro_e_falha_com_o_codigo()
    {
        var r = Criar(new SistemaFalso { CodigoAoCriar = 5 }).Criar("x");

        Assert.Equal(ResultadoPontoTipo.Falhou, r.Tipo);
        Assert.Equal(5u, r.CodigoDoWindows);
    }

    [Fact]
    public void Excecao_do_wmi_vira_falha_sem_derrubar_o_app()
    {
        var sistema = new SistemaFalso { ErroAoCriar = new UnauthorizedAccessException("Acesso negado") };

        var r = Criar(sistema).Criar("x");

        Assert.Equal(ResultadoPontoTipo.Falhou, r.Tipo);
        Assert.Contains("Acesso negado", r.Mensagem);
    }

    [Fact]
    public void Se_nao_consegue_listar_nao_tenta_criar()
    {
        var sistema = new SistemaFalso { ErroAoListar = new InvalidOperationException("sem WMI") };

        var r = Criar(sistema).Criar("x");

        Assert.Equal(ResultadoPontoTipo.Falhou, r.Tipo);
        Assert.Equal(0, sistema.ChamadasDeCriar);
    }

    [Fact]
    public void O_resultado_e_registrado_no_log()
    {
        Criar(new SistemaFalso { CodigoAoCriar = 1058 }).Criar("x");

        var texto = string.Concat(Directory.GetFiles(_pastaLog, "killpilot-*.log").Select(File.ReadAllText));
        Assert.Contains("[AVISO] Ponto de restauração: ProtecaoDesligada", texto);
    }
}
