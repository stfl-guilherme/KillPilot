using System.Security.AccessControl;
using System.Security.Principal;
using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>
/// Testes de quarentena e restauração. Só mexem em pastas temporárias e em chaves HKCU chamadas
/// "KillPilotTeste-*" (e em valores de teste em HKCU\...\Run), sempre desfeitos no final.
///
/// Os testes que usam caminhos REAIS do sistema (Windows, System32, perfil, HKLM\SOFTWARE...) rodam
/// sempre em modo simulação: a lista de proteção é consultada antes do modo simulação, então o
/// resultado esperado (Bloqueado) é o mesmo, e se a proteção falhasse nada seria alterado.
/// </summary>
public sealed class QuarentenaTests : IDisposable
{
    private const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly string _raiz = Directory.CreateTempSubdirectory("killpilot-quarentena-").FullName;
    private readonly List<string> _chavesCriadas = [];
    private readonly List<string> _valoresRunCriados = [];

    public void Dispose()
    {
        foreach (var chave in _chavesCriadas)
        {
            Registry.CurrentUser.DeleteSubKeyTree(chave, throwOnMissingSubKey: false);
        }

        using (var run = Registry.CurrentUser.OpenSubKey(ChaveRun, writable: true))
        {
            foreach (var nome in _valoresRunCriados)
            {
                run?.DeleteValue(nome, throwOnMissingValue: false);
            }
        }

        if (Directory.Exists(_raiz))
        {
            foreach (var d in new DirectoryInfo(_raiz).EnumerateDirectories("*", SearchOption.AllDirectories))
            {
                d.Attributes = FileAttributes.Normal;
            }

            Directory.Delete(_raiz, recursive: true);
        }
    }

    private OpcoesQuarentena Opcoes() => new()
    {
        PastaDeDados = Path.Combine(_raiz, "dados"),
        PastaDaQuarentenaNoVolume = _ => Path.Combine(_raiz, "quarentena"),
        ProtegerPastaDaQuarentena = false, // o ACL só é testado com administrador (ver abaixo)
    };

    private OperacoesDestrutivas Criar(bool simulacao = false, OpcoesQuarentena? opcoes = null)
    {
        opcoes ??= Opcoes();
        return new OperacoesDestrutivas(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs),
            opcoes,
            simulacao);
    }

    private string PastaComArquivos(string nome)
    {
        var pasta = Path.Combine(_raiz, "origem", nome);
        Directory.CreateDirectory(Path.Combine(pasta, "sub"));
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "conteudo A");
        File.WriteAllText(Path.Combine(pasta, "sub", "b.txt"), "conteudo B");
        return pasta;
    }

    private GerenciadorManifesto Manifesto() => new(Opcoes().ArquivoDoManifesto);

    // ------------------------------------------------------------ pastas

    [Fact]
    public void Mover_e_restaurar_pasta_devolve_tudo_como_estava()
    {
        var pasta = PastaComArquivos("Programa");
        var ops = Criar();

        var movida = ops.MoverPastaParaQuarentena(pasta, "Programa X", "F2");

        Assert.Equal(ResultadoTipo.Ok, movida.Tipo);
        Assert.False(Directory.Exists(pasta));
        var item = Manifesto().Obter(movida.Item!.Id)!;
        Assert.Equal(EstadoItem.EmQuarentena, item.Estado);
        Assert.Equal(pasta, item.CaminhoOriginal);
        Assert.NotNull(item.VolumeId);
        Assert.False(Path.IsPathRooted(item.CaminhoNaQuarentena)); // relativo à raiz do volume
        Assert.True(File.Exists(Path.Combine(Volumes.RaizDoVolume(item.VolumeId!)!, item.CaminhoNaQuarentena!, "a.txt")));

        var restaurada = ops.Restaurar(item.Id);

        Assert.Equal(ResultadoTipo.Ok, restaurada.Tipo);
        Assert.Equal("conteudo A", File.ReadAllText(Path.Combine(pasta, "a.txt")));
        Assert.Equal("conteudo B", File.ReadAllText(Path.Combine(pasta, "sub", "b.txt")));
        Assert.Equal(EstadoItem.Restaurado, Manifesto().Obter(item.Id)!.Estado);
    }

    [Fact]
    public void Modo_simulacao_nao_altera_nada()
    {
        var pasta = PastaComArquivos("Programa");

        var r = Criar(simulacao: true).MoverPastaParaQuarentena(pasta, "Programa X", "F2");

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.True(r.Sucesso);
        Assert.True(File.Exists(Path.Combine(pasta, "a.txt")));
        Assert.Empty(Manifesto().Itens());
        Assert.False(Directory.Exists(Path.Combine(_raiz, "quarentena")));
    }

    [Fact]
    public void A_simulacao_comeca_ligada_por_padrao()
    {
        Assert.True(OperacoesDestrutivas.Criar().Simulacao);
        Assert.True(new OperacoesDestrutivas(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            Manifesto(),
            new LogDeOperacoes(Path.Combine(_raiz, "logs")),
            Opcoes()).Simulacao);
    }

    [Theory]
    [InlineData("windows")]
    [InlineData("system32")]
    [InlineData("programfiles")]
    [InlineData("perfil")]
    [InlineData("documentos")]
    [InlineData("raiz")]
    public void Pastas_protegidas_nunca_sao_movidas(string qual)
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

        // Simulação de propósito: caminho real do sistema (ver o comentário da classe).
        var r = Criar(simulacao: true).MoverPastaParaQuarentena(caminho, "X", "F2");

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(Manifesto().Itens());
    }

    [Fact]
    public void Pasta_inexistente_devolve_nao_encontrado()
    {
        var r = Criar().MoverPastaParaQuarentena(Path.Combine(_raiz, "nao-existe"), "X", "F2");

        Assert.Equal(ResultadoTipo.NaoEncontrado, r.Tipo);
    }

    [Fact]
    public void Restaurar_nao_sobrescreve_quando_o_destino_ja_existe()
    {
        var pasta = PastaComArquivos("Programa");
        var ops = Criar();
        var id = ops.MoverPastaParaQuarentena(pasta, "X", "F2").Item!.Id;
        Directory.CreateDirectory(pasta); // algo novo ocupou o lugar
        File.WriteAllText(Path.Combine(pasta, "novo.txt"), "novo");

        var r = ops.Restaurar(id);

        Assert.Equal(ResultadoTipo.Conflito, r.Tipo);
        Assert.Equal("novo", File.ReadAllText(Path.Combine(pasta, "novo.txt")));
        Assert.False(File.Exists(Path.Combine(pasta, "a.txt")));
        Assert.Equal(EstadoItem.EmQuarentena, Manifesto().Obter(id)!.Estado);
    }

    [Fact]
    public void Disco_indisponivel_aparece_como_tal_sem_erro()
    {
        var pasta = PastaComArquivos("Programa");
        var ops = Criar();
        var item = Manifesto().Obter(ops.MoverPastaParaQuarentena(pasta, "X", "F2").Item!.Id)!;
        item.VolumeId = @"\\?\Volume{00000000-0000-0000-0000-000000000000}\"; // disco que não existe
        Manifesto().Gravar(item);

        var r = ops.Restaurar(item.Id);

        Assert.Equal(ResultadoTipo.DiscoIndisponivel, r.Tipo);
        Assert.True(OperacoesDestrutivas.DiscoIndisponivel(item));
        Assert.False(r.Sucesso);
    }

    [Fact]
    public void Manifesto_adulterado_nao_leva_a_pastas_fora_da_quarentena()
    {
        var pasta = PastaComArquivos("Programa");
        var ops = Criar();
        var item = Manifesto().Obter(ops.MoverPastaParaQuarentena(pasta, "X", "F2").Item!.Id)!;
        item.CaminhoNaQuarentena = Path.GetRelativePath(Path.GetPathRoot(_raiz)!, Path.Combine(_raiz, "origem"));
        Manifesto().Gravar(item);

        Assert.Equal(ResultadoTipo.Bloqueado, ops.Restaurar(item.Id).Tipo);
        Assert.Equal(ResultadoTipo.Bloqueado, ops.ApagarDefinitivamente(item.Id).Tipo);
    }

    [Fact]
    public void Manifesto_adulterado_nao_restaura_para_destino_protegido()
    {
        var pasta = PastaComArquivos("Programa");
        var item = Manifesto().Obter(Criar().MoverPastaParaQuarentena(pasta, "X", "F2").Item!.Id)!;
        item.CaminhoOriginal = Path.Combine(Environment.SystemDirectory, "KillPilotTeste");
        Manifesto().Gravar(item);

        // Simulação de propósito: o destino é dentro do System32 real.
        Assert.Equal(ResultadoTipo.Bloqueado, Criar(simulacao: true).Restaurar(item.Id).Tipo);
        Assert.False(Directory.Exists(item.CaminhoOriginal));
    }

    [Fact]
    public void Falha_ao_mover_deixa_tudo_no_lugar_e_sem_item_no_manifesto()
    {
        var pasta = PastaComArquivos("Programa");
        using var emUso = new FileStream(Path.Combine(pasta, "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None);

        var r = Criar().MoverPastaParaQuarentena(pasta, "X", "F2");

        Assert.Equal(ResultadoTipo.Falhou, r.Tipo);
        Assert.True(File.Exists(Path.Combine(pasta, "sub", "b.txt")));
        Assert.Empty(Manifesto().Itens());
    }

    [Fact]
    public void Apagar_definitivamente_remove_da_quarentena_e_impede_restaurar()
    {
        var pasta = PastaComArquivos("Programa");
        var ops = Criar();
        var id = ops.MoverPastaParaQuarentena(pasta, "X", "F2").Item!.Id;
        var item = Manifesto().Obter(id)!;
        var guardada = Path.Combine(Volumes.RaizDoVolume(item.VolumeId!)!, item.CaminhoNaQuarentena!);

        var r = ops.ApagarDefinitivamente(id);

        Assert.Equal(ResultadoTipo.Ok, r.Tipo);
        Assert.False(Directory.Exists(guardada));
        Assert.Equal(EstadoItem.ApagadoDefinitivamente, Manifesto().Obter(id)!.Estado);
        Assert.False(ops.Restaurar(id).Sucesso);
    }

    [Fact]
    public void Cada_operacao_e_registrada_no_log()
    {
        var pasta = PastaComArquivos("Programa");

        Criar().MoverPastaParaQuarentena(pasta, "X", "F2");
        Criar(simulacao: true).MoverPastaParaQuarentena(Environment.SystemDirectory, "X", "F2");

        var texto = string.Concat(Directory.GetFiles(Opcoes().PastaDosLogs, "killpilot-*.log").Select(File.ReadAllText));
        Assert.Contains("[INFO] Movida para a quarentena", texto);
        Assert.Contains("[AVISO] Protegido pela lista de proteção", texto);
    }

    [Fact]
    public void Volume_tem_id_estavel_e_volta_para_a_raiz()
    {
        var id = Volumes.IdDoVolume(_raiz);

        Assert.NotNull(id);
        Assert.StartsWith(@"\\?\Volume{", id);
        Assert.Equal(Path.GetPathRoot(_raiz), Volumes.RaizDoVolume(id), ignoreCase: true);
        Assert.Null(Volumes.RaizDoVolume(@"\\?\Volume{00000000-0000-0000-0000-000000000000}\"));
    }

    [Fact]
    public void Pasta_da_quarentena_e_oculta_de_sistema_e_so_para_administradores()
    {
        using var identidade = WindowsIdentity.GetCurrent();
        var ehAdministrador = new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator);

        // Skip explícito: aparece como "ignorado" no resultado, nunca como aprovado.
        Assert.SkipUnless(ehAdministrador, "requer administrador");

        var opcoes = new OpcoesQuarentena
        {
            PastaDeDados = Path.Combine(_raiz, "dados"),
            PastaDaQuarentenaNoVolume = _ => Path.Combine(_raiz, "quarentena"),
            ProtegerPastaDaQuarentena = true,
        };
        var pasta = PastaComArquivos("Programa");
        Criar(opcoes: opcoes).MoverPastaParaQuarentena(pasta, "X", "F2");

        var q = new DirectoryInfo(Path.Combine(_raiz, "quarentena"));
        Assert.True(q.Attributes.HasFlag(FileAttributes.Hidden | FileAttributes.System));
        var regras = q.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
        Assert.Equal(2, regras.Length);
    }

    // ------------------------------------------------------------ chaves de registro

    private string CriarChaveDeTeste()
    {
        var caminho = $@"Software\KillPilotTeste-{Guid.NewGuid():N}";
        _chavesCriadas.Add(caminho);
        using var chave = Registry.CurrentUser.CreateSubKey(caminho);
        chave.SetValue("Texto", "olá");
        chave.SetValue("Numero", 42, RegistryValueKind.DWord);
        chave.SetValue("Binario", new byte[] { 1, 2, 3 }, RegistryValueKind.Binary);
        using var sub = chave.CreateSubKey("Filha");
        sub.SetValue("Dentro", "sim");
        return caminho;
    }

    [Fact]
    public void Chave_e_exportada_apagada_e_restaurada_com_os_valores()
    {
        var caminho = CriarChaveDeTeste();
        var ops = Criar();
        var chave = new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho);

        var r = ops.ApagarChaveParaQuarentena(chave, "X", "R4");

        Assert.Equal(ResultadoTipo.Ok, r.Tipo);
        Assert.Null(Registry.CurrentUser.OpenSubKey(caminho));
        Assert.True(File.Exists(r.Item!.ArquivoReg));
        Assert.Contains("KillPilotTeste", File.ReadAllText(r.Item.ArquivoReg!));

        var restaurada = ops.Restaurar(r.Item.Id);

        Assert.Equal(ResultadoTipo.Ok, restaurada.Tipo);
        using var volta = Registry.CurrentUser.OpenSubKey(caminho)!;
        Assert.Equal("olá", volta.GetValue("Texto"));
        Assert.Equal(42, volta.GetValue("Numero"));
        Assert.Equal(new byte[] { 1, 2, 3 }, (byte[])volta.GetValue("Binario")!);
        using var filha = volta.OpenSubKey("Filha")!;
        Assert.Equal("sim", filha.GetValue("Dentro"));
    }

    [Fact]
    public void Restaurar_chave_nao_sobrescreve_se_ela_ja_existe()
    {
        var caminho = CriarChaveDeTeste();
        var ops = Criar();
        var r = ops.ApagarChaveParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho), "X", "R4");
        using (var nova = Registry.CurrentUser.CreateSubKey(caminho))
        {
            nova.SetValue("Texto", "diferente");
        }

        Assert.Equal(ResultadoTipo.Conflito, ops.Restaurar(r.Item!.Id).Tipo);
        using var atual = Registry.CurrentUser.OpenSubKey(caminho)!;
        Assert.Equal("diferente", atual.GetValue("Texto"));
    }

    [Fact]
    public void Simulacao_nao_apaga_chave()
    {
        var caminho = CriarChaveDeTeste();

        var r = Criar(simulacao: true).ApagarChaveParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho), "X", "R4");

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        Assert.NotNull(Registry.CurrentUser.OpenSubKey(caminho));
        Assert.Empty(Manifesto().Itens());
    }

    [Theory]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, "SOFTWARE")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, "SYSTEM")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, "Software")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft\Windows\CurrentVersion\Run")]
    public void Chaves_protegidas_nunca_sao_apagadas(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        // Simulação de propósito: chaves reais do sistema (ver o comentário da classe).
        var r = Criar(simulacao: true).ApagarChaveParaQuarentena(new ChaveRegistroRef(raiz, visao, caminho), "X", "R4");

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        Assert.Empty(Manifesto().Itens());
    }

    // ------------------------------------------------------------ valores (Run)

    private string ValorRunDeTeste(string nome, object dado, RegistryValueKind tipo)
    {
        _valoresRunCriados.Add(nome);
        using var run = Registry.CurrentUser.CreateSubKey(ChaveRun, writable: true);
        run.SetValue(nome, dado, tipo);
        return nome;
    }

    [Fact]
    public void Valor_de_Run_e_guardado_apagado_e_recriado_sem_tocar_nos_outros()
    {
        var sufixo = Guid.NewGuid().ToString("N");
        var alvo = ValorRunDeTeste($"KillPilotTeste-{sufixo}", @"%USERPROFILE%\KillPilotTeste\app.exe --x", RegistryValueKind.ExpandString);
        var vizinho = ValorRunDeTeste($"KillPilotTeste-vizinho-{sufixo}", "intocado", RegistryValueKind.String);
        var ops = Criar();
        var chave = new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, ChaveRun);

        var r = ops.ApagarValorParaQuarentena(chave, alvo, "X", "R8");

        Assert.Equal(ResultadoTipo.Ok, r.Tipo);
        using (var run = Registry.CurrentUser.OpenSubKey(ChaveRun)!)
        {
            Assert.Null(run.GetValue(alvo));
            Assert.Equal("intocado", run.GetValue(vizinho));
        }

        var item = Manifesto().Obter(r.Item!.Id)!;
        Assert.Equal(("ExpandString", @"%USERPROFILE%\KillPilotTeste\app.exe --x"), (item.TipoValor, item.DadoValor));

        Assert.Equal(ResultadoTipo.Ok, ops.Restaurar(item.Id).Tipo);
        using var depois = Registry.CurrentUser.OpenSubKey(ChaveRun)!;
        Assert.Equal(RegistryValueKind.ExpandString, depois.GetValueKind(alvo));
        // O texto com %VARIAVEL% volta CRU, sem ser expandido.
        Assert.Equal(@"%USERPROFILE%\KillPilotTeste\app.exe --x", depois.GetValue(alvo, null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        Assert.Equal("intocado", depois.GetValue(vizinho));
    }

    [Fact]
    public void Valor_binario_do_StartupApproved_volta_igual()
    {
        const string caminho = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        var nome = $"KillPilotTeste-{Guid.NewGuid():N}";
        byte[] binario = [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        using (var k = Registry.CurrentUser.CreateSubKey(caminho, writable: true))
        {
            k.SetValue(nome, binario, RegistryValueKind.Binary);
        }

        try
        {
            var ops = Criar();
            var chave = new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho);
            var id = ops.ApagarValorParaQuarentena(chave, nome, "X", "R8").Item!.Id;
            ops.Restaurar(id);

            using var volta = Registry.CurrentUser.OpenSubKey(caminho)!;
            Assert.Equal(binario, (byte[])volta.GetValue(nome)!);
        }
        finally
        {
            using var k = Registry.CurrentUser.OpenSubKey(caminho, writable: true);
            k?.DeleteValue(nome, throwOnMissingValue: false);
        }
    }

    [Fact]
    public void Restaurar_valor_nao_sobrescreve_valor_existente()
    {
        var nome = ValorRunDeTeste($"KillPilotTeste-{Guid.NewGuid():N}", "original", RegistryValueKind.String);
        var ops = Criar();
        var chave = new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, ChaveRun);
        var id = ops.ApagarValorParaQuarentena(chave, nome, "X", "R8").Item!.Id;
        ValorRunDeTeste(nome, "novo", RegistryValueKind.String);

        Assert.Equal(ResultadoTipo.Conflito, ops.Restaurar(id).Tipo);
        using var run = Registry.CurrentUser.OpenSubKey(ChaveRun)!;
        Assert.Equal("novo", run.GetValue(nome));
    }

    [Fact]
    public void Valores_fora_das_chaves_de_inicializacao_nao_sao_apagados()
    {
        var caminho = CriarChaveDeTeste();

        var r = Criar().ApagarValorParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, caminho), "Texto", "X", "R8");

        Assert.Equal(ResultadoTipo.Bloqueado, r.Tipo);
        using var chave = Registry.CurrentUser.OpenSubKey(caminho)!;
        Assert.Equal("olá", chave.GetValue("Texto"));
    }

    [Fact]
    public void Simulacao_nao_apaga_valor()
    {
        var nome = ValorRunDeTeste($"KillPilotTeste-{Guid.NewGuid():N}", "x", RegistryValueKind.String);

        var r = Criar(simulacao: true).ApagarValorParaQuarentena(new ChaveRegistroRef(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, ChaveRun), nome, "X", "R8");

        Assert.Equal(ResultadoTipo.Simulado, r.Tipo);
        using var run = Registry.CurrentUser.OpenSubKey(ChaveRun)!;
        Assert.Equal("x", run.GetValue(nome));
    }

    // ------------------------------------------------------------ serialização

    [Theory]
    [InlineData(RegistryValueKind.String, "texto")]
    [InlineData(RegistryValueKind.ExpandString, "%PATH%\\x")]
    [InlineData(RegistryValueKind.DWord, int.MinValue)]
    [InlineData(RegistryValueKind.QWord, long.MaxValue)]
    public void Valores_simples_fazem_ida_e_volta(RegistryValueKind tipo, object dado)
    {
        var s = SerializadorDeValor.Serializar(tipo, dado)!.Value;
        var volta = SerializadorDeValor.Desserializar(s.Tipo, s.Dado)!.Value;

        Assert.Equal((tipo, dado), (volta.Tipo, volta.Dado));
    }

    [Fact]
    public void Binario_e_multistring_fazem_ida_e_volta()
    {
        var b = SerializadorDeValor.Serializar(RegistryValueKind.Binary, new byte[] { 0, 255, 7 })!.Value;
        Assert.Equal(new byte[] { 0, 255, 7 }, (byte[])SerializadorDeValor.Desserializar(b.Tipo, b.Dado)!.Value.Dado);

        var m = SerializadorDeValor.Serializar(RegistryValueKind.MultiString, new[] { "a", "b" })!.Value;
        Assert.Equal(new[] { "a", "b" }, (string[])SerializadorDeValor.Desserializar(m.Tipo, m.Dado)!.Value.Dado);
    }

    [Fact]
    public void Tipo_desconhecido_nao_e_serializado_e_dado_corrompido_nao_e_lido()
    {
        Assert.Null(SerializadorDeValor.Serializar(RegistryValueKind.Unknown, new byte[] { 1 }));
        Assert.Null(SerializadorDeValor.Desserializar("DWord", "não é número"));
        Assert.Null(SerializadorDeValor.Desserializar("Binary", "###"));
        Assert.Null(SerializadorDeValor.Desserializar("Inventado", "x"));
    }

    // ------------------------------------------------------------ manifesto

    [Fact]
    public void Manifesto_grava_atualiza_e_esquece()
    {
        var m = Manifesto();
        var item = new ItemQuarentena { Id = Guid.NewGuid(), Programa = "X", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow };

        m.Gravar(item);
        item.Estado = EstadoItem.Restaurado;
        m.Gravar(item);

        Assert.Equal(EstadoItem.Restaurado, Assert.Single(new GerenciadorManifesto(m.Arquivo).Itens()).Estado);
        m.Esquecer(item.Id);
        Assert.Empty(m.Itens());
        Assert.False(File.Exists(m.Arquivo + ".tmp"));
    }
}
