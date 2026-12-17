using KillPilot.Core.Desinstalacao;
using KillPilot.Core.Programas;
using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;

namespace KillPilot.Tests;

/// <summary>Testes pedidos antes do marco 5: fluxo, reconciliação, .reg, F1 e dedupe. Nada aqui mexe no disco real (executor falso).</summary>
public sealed class MarcoCincoRevisaoTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("kp-m5-").FullName;

    public void Dispose()
    {
        var juncao = Path.Combine(_pasta, "juncao");
        if (Directory.Exists(juncao))
        {
            Directory.Delete(juncao, recursive: false); // só o link, nunca o alvo
        }

        Directory.Delete(_pasta, recursive: true);
    }

    private OpcoesQuarentena Opcoes() => new() { PastaDeDados = Path.Combine(_pasta, "dados"), ProtegerPastaDaQuarentena = false };

    // ---------------------------------------------------------------- .reg e reconciliação (executor falso)

    [Fact]
    public void Restaurar_recusa_reg_fora_da_pasta_de_backups()
    {
        var opcoes = Opcoes();
        var manifesto = new GerenciadorManifesto(opcoes.ArquivoDoManifesto);
        var fora = Path.Combine(_pasta, "outro.reg");
        File.WriteAllText(fora, "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\Software\\KillPilotTeste-x]\r\n");
        var item = new ItemQuarentena
        {
            Id = Guid.NewGuid(), Programa = "X", Regra = "R4", Tipo = TipoItem.ChaveRegistro, Estado = EstadoItem.EmQuarentena,
            DataUtc = DateTime.UtcNow, Raiz = RaizRegistro.CurrentUser, Visao = VisaoRegistro.Visao64,
            CaminhoChave = @"Software\KillPilotTeste-x", ArquivoReg = fora,
        };
        manifesto.Gravar(item);
        var executor = new ExecutorFalso();
        var operacoes = new OperacoesDestrutivas(new ListaProtecao(AmbienteDoSistema.Atual()), manifesto, new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, executor, simulacao: false);

        var r = operacoes.Restaurar(item.Id);

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(executor.Chamadas);
    }

    [Fact]
    public void Restaurar_recusa_reg_com_chave_alem_da_esperada()
    {
        var opcoes = Opcoes();
        Directory.CreateDirectory(opcoes.PastaDosBackupsReg);
        var reg = Path.Combine(opcoes.PastaDosBackupsReg, "a.reg");
        File.WriteAllText(reg, "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_CURRENT_USER\\Software\\KillPilotTeste-x]\r\n\r\n[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet]\r\n");
        var manifesto = new GerenciadorManifesto(opcoes.ArquivoDoManifesto);
        var item = new ItemQuarentena
        {
            Id = Guid.NewGuid(), Programa = "X", Regra = "R4", Tipo = TipoItem.ChaveRegistro, Estado = EstadoItem.EmQuarentena,
            DataUtc = DateTime.UtcNow, Raiz = RaizRegistro.CurrentUser, Visao = VisaoRegistro.Visao64,
            CaminhoChave = @"Software\KillPilotTeste-x", ArquivoReg = reg,
        };
        manifesto.Gravar(item);
        var executor = new ExecutorFalso();
        var operacoes = new OperacoesDestrutivas(new ListaProtecao(AmbienteDoSistema.Atual()), manifesto, new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, executor, simulacao: false);

        Assert.Equal(ResultadoTipo.Bloqueado, operacoes.Restaurar(item.Id).Tipo);
        Assert.Empty(executor.Chamadas);
    }

    [Fact]
    public void Reconciliar_pasta_em_andamento_cujo_movimento_terminou_vira_em_quarentena_e_o_que_nunca_andou_some()
    {
        var opcoes = Opcoes();
        var raiz = Volumes.RaizDoCaminho(_pasta)!;
        var volume = Volumes.IdDoVolume(_pasta)!;
        var origemMovida = Path.Combine(_pasta, "origem-movida");          // não existe mais
        var origemIntacta = Directory.CreateDirectory(Path.Combine(_pasta, "origem-intacta")).FullName;
        var destino = Directory.CreateDirectory(Path.Combine(_pasta, "q", "dest")).FullName;
        var manifesto = new GerenciadorManifesto(opcoes.ArquivoDoManifesto);
        ItemQuarentena Novo(string origem, string naQuarentena) => new()
        {
            Id = Guid.NewGuid(), Programa = "X", Regra = "F2", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmAndamento,
            DataUtc = DateTime.UtcNow, CaminhoOriginal = origem, VolumeId = volume,
            CaminhoNaQuarentena = Path.GetRelativePath(raiz, naQuarentena),
        };
        var movido = Novo(origemMovida, destino);
        var intacto = Novo(origemIntacta, Path.Combine(_pasta, "q", "inexistente"));
        manifesto.Gravar(movido);
        manifesto.Gravar(intacto);
        var operacoes = new OperacoesDestrutivas(new ListaProtecao(AmbienteDoSistema.Atual()), manifesto, new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, new ExecutorFalso(), simulacao: false);

        var n = operacoes.ReconciliarPendentes();

        Assert.Equal(2, n);
        Assert.Equal(EstadoItem.EmQuarentena, manifesto.Obter(movido.Id)!.Estado);
        Assert.Null(manifesto.Obter(intacto.Id));
    }

    [Fact]
    public void Reconciliar_nao_faz_nada_em_simulacao()
    {
        var opcoes = Opcoes();
        var manifesto = new GerenciadorManifesto(opcoes.ArquivoDoManifesto);
        var operacoes = new OperacoesDestrutivas(new ListaProtecao(AmbienteDoSistema.Atual()), manifesto, new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, new ExecutorFalso(), simulacao: true);
        Assert.Equal(0, operacoes.ReconciliarPendentes());
    }

    [Fact]
    public void Manifesto_corrompido_volta_pela_copia_bak()
    {
        var opcoes = Opcoes();
        var manifesto = new GerenciadorManifesto(opcoes.ArquivoDoManifesto);
        var a = new ItemQuarentena { Id = Guid.NewGuid(), Programa = "A", Regra = "F2", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow };
        var b = new ItemQuarentena { Id = Guid.NewGuid(), Programa = "B", Regra = "F2", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow };
        manifesto.Gravar(a);
        manifesto.Gravar(b);
        File.WriteAllText(opcoes.ArquivoDoManifesto, "{ corrompido");

        Assert.NotEmpty(manifesto.Itens()); // a .bak tem o estado anterior (pelo menos o item A)
    }

    // ---------------------------------------------------------------- achado 9 e pasta de dados

    [Fact]
    public void Quarentena_atras_de_junção_e_recusada()
    {
        var alvo = Directory.CreateDirectory(Path.Combine(_pasta, "alvo")).FullName;
        var opcoes = new OpcoesQuarentena
        {
            PastaDeDados = Path.Combine(_pasta, "dados"),
            ProtegerPastaDaQuarentena = false,
            PastaDaQuarentenaNoVolume = _ => Path.Combine(_pasta, "juncao"),
        };
        var juncao = Path.Combine(_pasta, "juncao");
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{juncao}\" \"{alvo}\"") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            p.WaitForExit();
        }

        var itemPasta = Directory.CreateDirectory(Path.Combine(_pasta, "programa-x")).FullName;
        var executor = new ExecutorFalso();
        var operacoes = new OperacoesDestrutivas(new ListaProtecao(AmbienteDoSistema.Atual()), new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, executor, simulacao: false);

        var r = operacoes.MoverPastaParaQuarentena(itemPasta, "X", "F2");

        Assert.Equal(ResultadoTipo.Falhou, r.Tipo);
        Assert.Empty(executor.Chamadas);
        Assert.True(Directory.Exists(itemPasta));
    }

    // ---------------------------------------------------------------- F1 e dedupe (varredura com sistema falso)

    [Fact]
    public void F1_fora_das_pastas_de_programas_e_Verificar()
    {
        var arquivos = new ArquivosFalsos().Pasta(@"D:\Games").Pasta(@"C:\Program Files\Foo");
        var r1 = VarrerComInstall("Foo", @"D:\Games", arquivos);
        Assert.Equal(SeloResiduo.Verificar, r1.Single(x => x.Caminho == @"D:\Games").Selo);
        var r2 = VarrerComInstall("Foo", @"C:\Program Files\Foo", arquivos);
        Assert.Equal(SeloResiduo.Seguro, r2.Single(x => x.Caminho == @"C:\Program Files\Foo").Selo);
    }

    [Fact]
    public void Dedupe_nao_depende_da_ordem_pai_seguro_esconde_filho()
    {
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\Foo").Pasta(@"C:\Program Files\Foo\Foo");
        var r = VarrerComInstall("Foo", @"C:\Program Files\Foo", arquivos);
        Assert.Single(r, x => x.Tipo == TipoResiduo.Pasta);
    }

    private static ProgramaInstalado Novo(string nome, string? local) =>
        new(nome, nome, "Contoso", "1.0", null, null, local, null, null, null, OrigemRegistro.MaquinaPrograma64, @"HKLM\...\" + nome);

    private static IReadOnlyList<Residuo> VarrerComInstall(string nome, string install, ArquivosFalsos arquivos)
    {
        var ambiente = new AmbienteDoSistema(@"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData",
            @"C:\Users\maria", @"C:\Users\maria\AppData\Roaming", @"C:\Users\maria\AppData\Local");
        var programa = Novo(nome, install);
        return new VarreduraResiduos(arquivos, new RegistroFalso(), ambiente).Executar(programa, [programa]);
    }

    // ---------------------------------------------------------------- fluxo

    [Fact]
    public void Fluxo_falha_de_um_item_nao_impede_os_outros()
    {
        var opcoes = Opcoes();
        var bom = Directory.CreateDirectory(Path.Combine(_pasta, "bom")).FullName;
        var inexistente = Path.Combine(_pasta, "nao-existe");
        var protegido = @"C:\Windows\System32";
        var operacoes = new OperacoesDestrutivas(new ListaProtecao(AmbienteDoSistema.Atual()), new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs), opcoes, new ExecutorFalso(), simulacao: true);
        var fluxo = new FluxoDeDesinstalacao(null!, null!, null!, operacoes, () => []);
        var programa = Novo("X", null);
        Residuo P(string c) => new(TipoResiduo.Pasta, c, SeloResiduo.Seguro, "F2", "teste");

        var r = fluxo.MoverParaQuarentena(programa, [P(protegido), P(inexistente), P(bom)]);

        Assert.Equal(3, r.Count);
        Assert.Equal(ResultadoTipo.Bloqueado, r[0].Resultado.Tipo);
        Assert.Equal(ResultadoTipo.NaoEncontrado, r[1].Resultado.Tipo);
        Assert.Equal(ResultadoTipo.Simulado, r[2].Resultado.Tipo); // o terceiro foi tentado apesar das falhas anteriores
    }
}

/// <summary>2ª revisão externa: raízes, F1 genérico, F9 no F1 e pasta do programa.</summary>
public class SegundaRevisaoRegrasTests
{
    private static readonly AmbienteDoSistema Amb = new(@"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData",
        @"C:\Users\maria", @"C:\Users\maria\AppData\Roaming", @"C:\Users\maria\AppData\Local");

    private static ProgramaInstalado P(string nome, string? local, string? icone = null, string? desinstalar = null) =>
        new(nome, nome, "Contoso", "1.0", null, null, local, desinstalar, null, icone, OrigemRegistro.MaquinaPrograma64, @"HKLM\...\" + nome);

    [Theory]
    [InlineData(@"C:\Program Files\Common Files")]
    [InlineData(@"C:\Program Files (x86)\Common Files")]
    [InlineData(@"C:\ProgramData\Package Cache")]
    [InlineData(@"C:\Users\maria\AppData\Local\Programs")]
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs")]
    [InlineData(@"C:\Users\maria\AppData\Roaming\Microsoft\Windows\Start Menu\Programs")]
    public void Raizes_pedidas_na_revisao_sao_protegidas(string caminho) =>
        Assert.True(new ListaProtecao(Amb).EhCaminhoProtegido(caminho), caminho);

    [Fact]
    public void Filho_de_Programs_continua_liberado() =>
        Assert.False(new ListaProtecao(Amb).EhCaminhoProtegido(@"C:\Users\maria\AppData\Local\Programs\Foo"));

    [Theory]
    [InlineData(@"C:\Program Files\Games")]
    [InlineData(@"C:\Program Files\Documents")]
    public void F1_de_pasta_generica_vira_Verificar(string install)
    {
        var arquivos = new ArquivosFalsos().Pasta(install);
        var p = P("Foo", install);
        var r = new VarreduraResiduos(arquivos, new RegistroFalso(), Amb).Executar(p, [p], TestContext.Current.CancellationToken);
        Assert.Equal(SeloResiduo.Verificar, r.Single(x => x.Caminho == install).Selo);
    }

    [Theory]
    [InlineData("apple")]
    [InlineData("logitech")]
    [InlineData("jetbrains")]
    [InlineData("epicgames")]
    [InlineData("default")]
    public void Novos_nomes_genericos(string nome) => Assert.True(NomesGenericos.EstaNaLista(nome));

    [Fact]
    public void Pasta_do_programa_nunca_vem_do_UninstallString()
    {
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\Foo");
        var id = new IdentidadePrograma(P("Foo", null, null, @"""C:\Program Files\Foo\unins000.exe"""), Amb, arquivos);
        Assert.Null(id.PastaDoPrograma);
    }

    [Fact]
    public void Pasta_do_programa_vem_do_DisplayIcon_dentro_de_raiz_conhecida()
    {
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\Foo");
        Assert.Equal(@"C:\Program Files\Foo", new IdentidadePrograma(P("Foo", null, @"C:\Program Files\Foo\foo.exe"), Amb, arquivos).PastaDoPrograma);
        Assert.Null(new IdentidadePrograma(P("Foo", null, @"D:\Outro\foo.exe"), Amb, new ArquivosFalsos().Pasta(@"D:\Outro")).PastaDoPrograma);
    }

    [Fact]
    public void InstallLocation_fora_das_raizes_conhecidas_nao_vira_pasta_do_programa()
    {
        var arquivos = new ArquivosFalsos().Pasta(@"D:\Jogos\Foo");
        Assert.Null(new IdentidadePrograma(P("Foo", @"D:\Jogos\Foo"), Amb, arquivos).PastaDoPrograma);
    }
}
