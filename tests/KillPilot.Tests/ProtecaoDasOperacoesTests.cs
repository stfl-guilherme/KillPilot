using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>
/// Caminhos REAIS do sistema (Windows, System32, perfil, HKLM\SOFTWARE...) com o executor FALSO e a
/// simulação DESLIGADA. Cada teste afirma duas coisas: a lista de proteção bloqueou E o executor nunca
/// foi chamado. Assim a proteção é provada sozinha, sem depender do modo simulação, e a suíte pode
/// rodar elevada sem risco: nenhum código que altera disco ou registro é executado aqui.
/// (Alguns testes criam chaves HKCU "KillPilotTeste-*" só como cenário; elas são removidas no fim.)
/// </summary>
public sealed class ProtecaoDasOperacoesTests : IDisposable
{
    private const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly string _raiz = Directory.CreateTempSubdirectory("killpilot-protecao-").FullName;
    private readonly List<string> _chavesCriadas = [];

    public void Dispose()
    {
        foreach (var chave in _chavesCriadas)
        {
            Registry.CurrentUser.DeleteSubKeyTree(chave, throwOnMissingSubKey: false);
        }

        Directory.Delete(_raiz, recursive: true);
    }

    private OpcoesQuarentena Opcoes() => new()
    {
        PastaDeDados = Path.Combine(_raiz, "dados"),
        PastaDaQuarentenaNoVolume = _ => Path.Combine(_raiz, "quarentena"),
        ProtegerPastaDaQuarentena = false,
    };

    private GerenciadorManifesto Manifesto() => new(Opcoes().ArquivoDoManifesto);

    private OperacoesDestrutivas Criar(ExecutorFalso executor, bool simulacao = false) => new(
        new ListaProtecao(AmbienteDoSistema.Atual()),
        Manifesto(),
        new LogDeOperacoes(Opcoes().PastaDosLogs),
        Opcoes(),
        executor,
        simulacao);

    private string CriarChaveDeTeste()
    {
        var caminho = $@"Software\KillPilotTeste-{Guid.NewGuid():N}";
        _chavesCriadas.Add(caminho);
        using var chave = Registry.CurrentUser.CreateSubKey(caminho);
        chave.SetValue("Texto", "olá");
        return caminho;
    }

    // ------------------------------------------------------------ pastas reais do sistema

    [Theory]
    [InlineData("windows")]
    [InlineData("system32")]
    [InlineData("programfiles")]
    [InlineData("perfil")]
    [InlineData("documentos")]
    [InlineData("raiz")]
    public void Pastas_protegidas_sao_bloqueadas_e_o_executor_nunca_e_chamado(string qual)
    {
        var caminho = qual switch
        {
            "windows" => Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "system32" => Environment.SystemDirectory,
            "programfiles" => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "perfil" => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "documentos" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            _ => Path.GetPathRoot(_raiz)!,
        };
        var executor = new ExecutorFalso();

        var r = Criar(executor).MoverPastaParaQuarentena(caminho, "X", "F2");

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.Empty(Manifesto().Itens());
    }

    // ------------------------------------------------------------ chaves reais do sistema

    [Theory]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, "SOFTWARE")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, "SYSTEM")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, "Software")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft\Windows\CurrentVersion\Run")]
    public void Chaves_protegidas_sao_bloqueadas_e_o_executor_nunca_e_chamado(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        var executor = new ExecutorFalso();

        var r = Criar(executor).ApagarChaveParaQuarentena(new ChaveRegistroRef(raiz, visao, caminho), "X", "R4");

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.Empty(Manifesto().Itens());
    }

    [Fact]
    public void Valores_fora_das_chaves_de_inicializacao_sao_bloqueados_e_o_executor_nunca_e_chamado()
    {
        var caminho = CriarChaveDeTeste();
        var executor = new ExecutorFalso();

        var r = Criar(executor).ApagarValorParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho), "Texto", "X", "R8");

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        using var chave = Registry.CurrentUser.OpenSubKey(caminho)!;
        Assert.Equal("olá", chave.GetValue("Texto"));
    }

    // ------------------------------------------------------------ manifesto adulterado (item escrito à mão, sem mover nada)

    private ItemQuarentena ItemEmQuarentena(string caminhoOriginal, string caminhoNaQuarentena)
    {
        var item = new ItemQuarentena
        {
            Id = Guid.NewGuid(),
            Programa = "X",
            Tipo = TipoItem.Pasta,
            Estado = EstadoItem.EmQuarentena,
            DataUtc = DateTime.UtcNow,
            CaminhoOriginal = caminhoOriginal,
            VolumeId = Volumes.IdDoVolume(_raiz),
            CaminhoNaQuarentena = caminhoNaQuarentena,
        };
        Manifesto().Gravar(item);
        return item;
    }

    [Fact]
    public void Manifesto_adulterado_para_fora_da_quarentena_e_bloqueado_sem_chamar_o_executor()
    {
        var fora = Path.GetRelativePath(Path.GetPathRoot(_raiz)!, Path.Combine(_raiz, "origem"));
        var item = ItemEmQuarentena(Path.Combine(_raiz, "destino-qualquer"), fora);
        var executor = new ExecutorFalso();
        var ops = Criar(executor);

        Assert.Equal(ResultadoTipo.Bloqueado, ops.Restaurar(item.Id).Tipo);
        Assert.Equal(ResultadoTipo.Bloqueado, ops.ApagarDefinitivamente(item.Id).Tipo);
        Assert.Empty(executor.Chamadas);
    }

    [Fact]
    public void Manifesto_adulterado_com_destino_protegido_e_bloqueado_sem_chamar_o_executor()
    {
        var dentro = Path.GetRelativePath(Path.GetPathRoot(_raiz)!, Path.Combine(_raiz, "quarentena", "abc", "Programa"));
        var item = ItemEmQuarentena(Path.Combine(Environment.SystemDirectory, "KillPilotTeste"), dentro);
        var executor = new ExecutorFalso();

        var r = Criar(executor).Restaurar(item.Id);

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.False(Directory.Exists(Path.Combine(Environment.SystemDirectory, "KillPilotTeste")));
    }

    // ------------------------------------------------------------ simulação e inexistente

    [Fact]
    public void Simulacao_de_pasta_nao_chama_o_executor()
    {
        var pasta = Path.Combine(_raiz, "origem", "Programa");
        Directory.CreateDirectory(pasta);
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "x");
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).MoverPastaParaQuarentena(pasta, "X", "F2");

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.True(File.Exists(Path.Combine(pasta, "a.txt")));
        Assert.Empty(Manifesto().Itens());
    }

    [Fact]
    public void Simulacao_de_restauracao_nao_chama_o_executor()
    {
        var quarentena = Path.Combine(_raiz, "quarentena");
        var id = Guid.NewGuid();
        var naQuarentena = Path.Combine(quarentena, id.ToString("N"), "Programa");
        Directory.CreateDirectory(naQuarentena);
        var volume = Volumes.IdDoVolume(naQuarentena)!;
        var raizDoVolume = Volumes.RaizDoVolume(volume)!;
        Manifesto().Gravar(new ItemQuarentena
        {
            Id = id, Programa = "X", Regra = "F2", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow,
            VolumeId = volume, CaminhoOriginal = Path.Combine(_raiz, "origem-restaurada", "Programa"),
            CaminhoNaQuarentena = Path.GetRelativePath(raizDoVolume, naQuarentena),
        });
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).Restaurar(id);

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.True(Directory.Exists(naQuarentena));
        Assert.False(Directory.Exists(Path.Combine(_raiz, "origem-restaurada")));
    }

    // ---- chave e valor de registro: restaurar e apagar definitivamente, SEMPRE em simulação com executor que falha se chamado

    private (Guid Id, string Caminho, string ArquivoReg) ItemDeChaveNaQuarentena()
    {
        var id = Guid.NewGuid();
        var caminho = $@"Software\KillPilotTeste-{Guid.NewGuid():N}"; // não existe no registro: o teste só LÊ
        var arquivoReg = Path.Combine(Opcoes().PastaDosBackupsReg, id.ToString("N") + ".reg");
        Directory.CreateDirectory(Path.GetDirectoryName(arquivoReg)!);
        File.WriteAllText(arquivoReg, "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\" + caminho + "]\r\n");
        Manifesto().Gravar(new ItemQuarentena
        {
            Id = id, Programa = "X", Regra = "F5", Tipo = TipoItem.ChaveRegistro, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow,
            Raiz = RaizRegistro.CurrentUser, Visao = VisaoRegistro.Visao64, CaminhoChave = caminho, ArquivoReg = arquivoReg,
        });
        return (id, caminho, arquivoReg);
    }

    private Guid ItemDeValorNaQuarentena()
    {
        var id = Guid.NewGuid();
        var dado = SerializadorDeValor.Serializar(Microsoft.Win32.RegistryValueKind.String, "C:\\Teste\\app.exe")!.Value;
        Manifesto().Gravar(new ItemQuarentena
        {
            Id = id, Programa = "X", Regra = "F5", Tipo = TipoItem.ValorRegistro, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow,
            Raiz = RaizRegistro.CurrentUser, Visao = VisaoRegistro.Visao64, CaminhoChave = ChaveRun,
            NomeValor = $"KillPilotTeste-{Guid.NewGuid():N}", TipoValor = dado.Tipo, DadoValor = dado.Dado,
        });
        return id;
    }

    [Fact]
    public void Simulacao_de_restaurar_chave_nao_chama_o_executor()
    {
        var (id, caminho, arquivoReg) = ItemDeChaveNaQuarentena();
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).Restaurar(id);

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.Equal(EstadoItem.EmQuarentena, Manifesto().Obter(id)!.Estado);
        Assert.True(File.Exists(arquivoReg));
        Assert.Null(Registry.CurrentUser.OpenSubKey(caminho));
    }

    [Fact]
    public void Simulacao_de_restaurar_valor_nao_chama_o_executor()
    {
        var id = ItemDeValorNaQuarentena();
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).Restaurar(id);

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.Equal(EstadoItem.EmQuarentena, Manifesto().Obter(id)!.Estado);
        using var run = Registry.CurrentUser.OpenSubKey(ChaveRun);
        Assert.DoesNotContain(Manifesto().Obter(id)!.NomeValor!, run!.GetValueNames());
    }

    [Fact]
    public void Simulacao_de_apagar_definitivamente_chave_nao_chama_o_executor()
    {
        var (id, _, arquivoReg) = ItemDeChaveNaQuarentena();
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).ApagarDefinitivamente(id);

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.True(File.Exists(arquivoReg)); // o backup .reg continua lá
        Assert.Equal(EstadoItem.EmQuarentena, Manifesto().Obter(id)!.Estado);
    }

    [Fact]
    public void Simulacao_de_apagar_definitivamente_valor_nao_chama_o_executor()
    {
        var id = ItemDeValorNaQuarentena();
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).ApagarDefinitivamente(id);

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.Equal(EstadoItem.EmQuarentena, Manifesto().Obter(id)!.Estado);
    }

    [Fact]
    public void Simulacao_de_apagar_definitivamente_nao_chama_o_executor()
    {
        var id = Guid.NewGuid();
        var naQuarentena = Path.Combine(_raiz, "quarentena", id.ToString("N"), "Programa");
        Directory.CreateDirectory(naQuarentena);
        var volume = Volumes.IdDoVolume(naQuarentena)!;
        Manifesto().Gravar(new ItemQuarentena
        {
            Id = id, Programa = "X", Regra = "F2", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow,
            VolumeId = volume, CaminhoOriginal = Path.Combine(_raiz, "origem", "Programa"),
            CaminhoNaQuarentena = Path.GetRelativePath(Volumes.RaizDoVolume(volume)!, naQuarentena),
        });
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).ApagarDefinitivamente(id);

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.True(Directory.Exists(naQuarentena));
    }

    [Fact]
    public void Simulacao_de_chave_nao_chama_o_executor()
    {
        var caminho = CriarChaveDeTeste();
        var executor = new ExecutorFalso();

        var r = Criar(executor, simulacao: true).ApagarChaveParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho), "X", "R4");

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.NotNull(Registry.CurrentUser.OpenSubKey(caminho));
        Assert.Empty(Manifesto().Itens());
    }

    [Fact]
    public void Simulacao_de_valor_nao_chama_o_executor()
    {
        var nome = $"KillPilotTeste-{Guid.NewGuid():N}";
        using (var run = Registry.CurrentUser.CreateSubKey(ChaveRun, writable: true))
        {
            run.SetValue(nome, "x", RegistryValueKind.String);
        }

        try
        {
            var executor = new ExecutorFalso();

            var r = Criar(executor, simulacao: true).ApagarValorParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, ChaveRun), nome, "X", "R8");

            Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
            Assert.Empty(executor.Chamadas);
            using var depois = Registry.CurrentUser.OpenSubKey(ChaveRun)!;
            Assert.Equal("x", depois.GetValue(nome));
        }
        finally
        {
            using var run = Registry.CurrentUser.OpenSubKey(ChaveRun, writable: true);
            run?.DeleteValue(nome, throwOnMissingValue: false);
        }
    }

    [Fact]
    public void Pasta_inexistente_devolve_nao_encontrado_sem_chamar_o_executor()
    {
        var executor = new ExecutorFalso();

        var r = Criar(executor).MoverPastaParaQuarentena(Path.Combine(_raiz, "nao-existe"), "X", "F2");

        Assert.Equal(ResultadoTipo.NaoEncontrado, r.Tipo);
        Assert.Empty(executor.Chamadas);
    }
}
