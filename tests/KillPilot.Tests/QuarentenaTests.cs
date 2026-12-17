using System.Security.AccessControl;
using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>
/// Testes com o executor REAL: movem, apagam e restauram DE VERDADE, mas só em pastas temporárias
/// (%TEMP%) e em chaves/valores HKCU chamados "KillPilotTeste-*", sempre desfeitos no final.
///
/// Proteção extra: se a suíte estiver rodando COM ADMINISTRADOR fora do Windows Sandbox, todos os testes
/// desta classe são pulados ("elevado fora do Sandbox"). Os testes com caminhos reais do sistema ficam em
/// <see cref="ProtecaoDasOperacoesTests"/>, com executor falso.
/// </summary>
public sealed class QuarentenaTests : IDisposable
{
    private const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private readonly string _raiz;
    private readonly List<string> _chavesCriadas = [];
    private readonly List<string> _valoresRunCriados = [];

    public QuarentenaTests()
    {
        // Primeiro de tudo, antes de criar qualquer coisa.
        AmbienteDeTeste.PularSeElevadoForaDoSandbox();
        _raiz = Directory.CreateTempSubdirectory("killpilot-quarentena-").FullName;
    }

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

        if (_raiz is not null && Directory.Exists(_raiz))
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
        ProtegerPastaDaQuarentena = false, // o ACL só é testado em um teste próprio (abaixo)
    };

    private OperacoesDestrutivas Criar(OpcoesQuarentena? opcoes = null)
    {
        opcoes ??= Opcoes();
        return OperacoesDestrutivas.ComExecutorReal(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs),
            opcoes,
            simulacao: false, escopoDeTeste: true);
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
    public void Operacoes_sao_registradas_no_log()
    {
        var pasta = PastaComArquivos("Programa");
        var ops = Criar();

        ops.MoverPastaParaQuarentena(pasta, "X", "F2");
        ops.MoverPastaParaQuarentena(Path.Combine(_raiz, "nao-existe"), "X", "F2");

        var texto = string.Concat(Directory.GetFiles(Opcoes().PastaDosLogs, "killpilot-*.log").Select(File.ReadAllText));
        Assert.Contains("[INFO] Movida para a quarentena", texto);
        Assert.Contains("[AVISO] Pasta não encontrada", texto);
    }

    [Fact]
    public void Pasta_da_quarentena_e_oculta_de_sistema_e_so_para_administradores()
    {
        // Skip explícito: aparece como "ignorado" no resultado, nunca como aprovado.
        Assert.SkipUnless(AmbienteDeTeste.EstaElevado(), "requer administrador");

        var opcoes = new OpcoesQuarentena
        {
            PastaDeDados = Path.Combine(_raiz, "dados"),
            PastaDaQuarentenaNoVolume = _ => Path.Combine(_raiz, "quarentena"),
            ProtegerPastaDaQuarentena = true,
        };
        var pasta = PastaComArquivos("Programa");
        Criar(opcoes).MoverPastaParaQuarentena(pasta, "X", "F2");

        var q = new DirectoryInfo(Path.Combine(_raiz, "quarentena"));
        Assert.True(q.Attributes.HasFlag(FileAttributes.Hidden | FileAttributes.System));
        var regras = q.GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<FileSystemAccessRule>().ToArray();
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
}
