using KillPilot.Core.Programas;
using KillPilot.Core.Protecao;
using KillPilot.Core.Residuos;

namespace KillPilot.Tests;

public class VarreduraResiduosTests
{
    private static readonly AmbienteDoSistema Ambiente = new(
        PastaWindows: @"C:\Windows",
        ProgramFiles: @"C:\Program Files",
        ProgramFilesX86: @"C:\Program Files (x86)",
        ProgramData: @"C:\ProgramData",
        PerfilDoUsuario: @"C:\Users\maria",
        AppDataRoaming: @"C:\Users\maria\AppData\Roaming",
        AppDataLocal: @"C:\Users\maria\AppData\Local");

    private const string PF = @"C:\Program Files";
    private const string AppData = @"C:\Users\maria\AppData\Roaming";
    private const string Local = @"C:\Users\maria\AppData\Local";
    private const string MenuComum = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs";
    private const long MB = 1024 * 1024;

    private static ProgramaInstalado Programa(
        string nome = "7-Zip 24.08 (x64)",
        string? editor = "Igor Pavlov",
        string chave = "7-Zip",
        string? local = @"C:\Program Files\7-Zip",
        string? icone = null,
        OrigemRegistro origem = OrigemRegistro.MaquinaPrograma64) =>
        new(chave, nome, editor, "24.08", "20260105", null, local, $@"{local}\Uninstall.exe", null, icone, origem, @"HKLM\...\" + chave);

    private static IReadOnlyList<Residuo> Varrer(
        ProgramaInstalado alvo,
        ArquivosFalsos arquivos,
        RegistroFalso? registro = null,
        params ProgramaInstalado[] outros)
    {
        var todos = new[] { alvo }.Concat(outros).ToArray();
        return new VarreduraResiduos(arquivos, registro ?? new RegistroFalso(), Ambiente).Executar(alvo, todos);
    }

    private static Residuo? Achar(IReadOnlyList<Residuo> r, string caminho) =>
        r.FirstOrDefault(x => string.Equals(x.Caminho, caminho, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------ normalização

    [Theory]
    [InlineData("7-Zip 24.08 (x64)", "7zip")]
    [InlineData("Notepad++ (64-bit x64)", "notepad++")]
    [InlineData("Python 3.12.7 (64-bit)", "python")]
    [InlineData("Visual Studio Community 2026", "visualstudiocommunity")]
    [InlineData("Ação Rápida", "acaorapida")]
    [InlineData("VLC media player", "vlcmediaplayer")]
    public void Nome_compacto(string nome, string esperado) =>
        Assert.Equal(esperado, Normalizador.Compacto(Normalizador.TokensDoNome(nome)));

    [Theory]
    [InlineData("Igor Pavlov", "igorpavlov")]
    [InlineData("NVIDIA Corporation", "nvidia")]
    [InlineData("Mozilla Foundation", "mozilla")]
    [InlineData("Discord Inc.", "discord")]
    public void Editor_compacto(string editor, string esperado) =>
        Assert.Equal(esperado, Normalizador.Compacto(Normalizador.TokensDoEditor(editor)));

    [Theory]
    [InlineData(@"C:\Program Files\App\app.exe", @"C:\Program Files\App\app.exe")]
    [InlineData(@"""C:\Program Files\My App\app.exe"" --silent", @"C:\Program Files\My App\app.exe")]
    [InlineData(@"C:\Program Files\My App\app.exe -x", @"C:\Program Files\My App\app.exe")]
    [InlineData(@"C:\Program Files\App\app.exe,0", @"C:\Program Files\App\app.exe")]
    [InlineData(@"""C:\Program Files\App\app.EXE"",1", @"C:\Program Files\App\app.EXE")]
    public void Extrai_executavel_do_comando(string comando, string esperado) =>
        Assert.Equal(esperado, Comandos.ExtrairExecutavel(comando));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("regsvr32 /s algo.dll")]
    public void Comando_sem_exe_devolve_nulo(string? comando) => Assert.Null(Comandos.ExtrairExecutavel(comando));

    // ------------------------------------------------------------ arquivos e pastas

    [Fact]
    public void F1_install_location_e_seguro()
    {
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip");

        var r = Varrer(Programa(), arquivos);

        var item = Assert.Single(r);
        Assert.Equal(("F1", SeloResiduo.Seguro), (item.Regra, item.Selo));
        Assert.True(item.MarcadoPorPadrao);
    }

    [Fact]
    public void F1_vale_tambem_em_appdata_instalacao_por_usuario()
    {
        var local = $@"{Local}\Discord";
        var arquivos = new ArquivosFalsos().Pasta(local);

        var r = Varrer(Programa("Discord", "Discord Inc.", "Discord", local), arquivos);

        Assert.Equal(SeloResiduo.Seguro, Achar(r, local)!.Selo);
    }

    [Fact]
    public void F2_programa_em_program_data_e_seguro_e_F4_em_appdata_e_provavel()
    {
        var arquivos = new ArquivosFalsos()
            .Pasta($@"{PF}\7-Zip")
            .Pasta(@"C:\ProgramData\7-Zip")
            .Pasta($@"{AppData}\7-Zip");

        var r = Varrer(Programa(), arquivos);

        Assert.Equal(("F2", SeloResiduo.Seguro), (Achar(r, @"C:\ProgramData\7-Zip")!.Regra, Achar(r, @"C:\ProgramData\7-Zip")!.Selo));
        Assert.Equal(("F4", SeloResiduo.Provavel), (Achar(r, $@"{AppData}\7-Zip")!.Regra, Achar(r, $@"{AppData}\7-Zip")!.Selo));
    }

    [Fact]
    public void F3_pasta_do_menu_iniciar_e_segura()
    {
        var menu = $@"{MenuComum}\7-Zip";
        var r = Varrer(Programa(), new ArquivosFalsos().Pasta(menu));

        var item = Achar(r, menu)!;
        Assert.Equal(("F3", SeloResiduo.Seguro), (item.Regra, item.Selo));
    }

    [Fact]
    public void Editor_mais_programa_e_seguro_e_a_pasta_do_editor_nao_e_oferecida()
    {
        var arquivos = new ArquivosFalsos().Pasta($@"{PF}\Igor Pavlov\7-Zip");

        var r = Varrer(Programa(local: null), arquivos);

        Assert.Equal(SeloResiduo.Seguro, Achar(r, $@"{PF}\Igor Pavlov\7-Zip")!.Selo);
        Assert.Null(Achar(r, $@"{PF}\Igor Pavlov"));
    }

    [Fact]
    public void Editor_generico_so_serve_de_conteiner()
    {
        var programa = Programa("Chrome", "Google LLC", "Chrome", null);
        var arquivos = new ArquivosFalsos().Pasta($@"{PF}\Google\Chrome").Pasta($@"{PF}\Google\Drive");

        var r = Varrer(programa, arquivos);

        Assert.Equal(SeloResiduo.Seguro, Achar(r, $@"{PF}\Google\Chrome")!.Selo);
        Assert.Null(Achar(r, $@"{PF}\Google"));
        Assert.Null(Achar(r, $@"{PF}\Google\Drive"));
    }

    [Fact]
    public void F5_so_o_editor_sem_outros_programas_e_provavel()
    {
        var r = Varrer(Programa(local: null), new ArquivosFalsos().Pasta($@"{PF}\Igor Pavlov"));

        var item = Achar(r, $@"{PF}\Igor Pavlov")!;
        Assert.Equal(("F5", SeloResiduo.Provavel), (item.Regra, item.Selo));
    }

    [Fact]
    public void F7_so_o_editor_com_outros_programas_do_mesmo_editor_e_verificar()
    {
        var outro = Programa("FAR Manager", "Igor Pavlov", "FAR", @"C:\Program Files\FAR");

        var r = Varrer(Programa(local: null), new ArquivosFalsos().Pasta($@"{PF}\Igor Pavlov").Pasta(@"C:\Program Files\FAR"), null, outro);

        var item = Achar(r, $@"{PF}\Igor Pavlov")!;
        Assert.Equal(("F7", SeloResiduo.Verificar), (item.Regra, item.Selo));
    }

    [Fact]
    public void F6_contem_e_provavel_e_F8_parcial_e_verificar()
    {
        var programa = Programa("Visual Studio Community 2026", "Contoso", "VSCommunity", null);
        var arquivos = new ArquivosFalsos()
            .Pasta($@"{PF}\Visual Studio Community Extras") // contém o nome inteiro
            .Pasta($@"{PF}\Visual Studio Tools");           // só 2 palavras em comum

        var r = Varrer(programa, arquivos);

        Assert.Equal(("F6", SeloResiduo.Provavel), (Achar(r, $@"{PF}\Visual Studio Community Extras")!.Regra, Achar(r, $@"{PF}\Visual Studio Community Extras")!.Selo));
        Assert.Equal(("F8", SeloResiduo.Verificar), (Achar(r, $@"{PF}\Visual Studio Tools")!.Regra, Achar(r, $@"{PF}\Visual Studio Tools")!.Selo));
    }

    [Theory]
    [InlineData("Data")]
    [InlineData("Cache")]
    [InlineData("Common Files")]
    [InlineData("Updater")]
    [InlineData("Microsoft")]
    [InlineData("Packages")]
    [InlineData("Ab")]
    public void Nomes_genericos_nunca_casam(string pasta)
    {
        // Programa chamado como a pasta genérica: mesmo assim a pasta não é candidata.
        var programa = Programa(pasta, "Contoso", pasta, null);

        var r = Varrer(programa, new ArquivosFalsos().Pasta($@"{AppData}\{pasta}").Pasta($@"C:\ProgramData\{pasta}"));

        Assert.Empty(r);
    }

    [Fact]
    public void Pasta_de_outro_programa_nunca_e_candidata()
    {
        var outro = Programa("7-Zip Extras", "Outro", "Extras", @"C:\Program Files\7-Zip\Extras");
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip\Extras");

        var r = Varrer(Programa(), arquivos, null, outro);

        // A pasta 7-Zip abriga outro programa: fica de fora.
        Assert.Empty(r);
    }

    [Fact]
    public void Pasta_protegida_nunca_e_candidata()
    {
        // O InstallLocation está dentro do Windows: protegido.
        var programa = Programa("Foo", "Contoso", "Foo", @"C:\Windows\Foo");

        Assert.Empty(Varrer(programa, new ArquivosFalsos().Pasta(@"C:\Windows\Foo")));
    }

    [Fact]
    public void F9_pasta_grande_rebaixa_um_nivel_inclusive_o_F1()
    {
        var arquivos = new ArquivosFalsos()
            .Pasta($@"{PF}\7-Zip", 800 * MB)            // F1 Seguro → Provável (2ª revisão externa)
            .Pasta(@"C:\ProgramData\7-Zip", 800 * MB)   // F2 Seguro → Provável
            .Pasta($@"{AppData}\7-Zip", 800 * MB);      // F4 Provável → Verificar

        var r = Varrer(Programa(), arquivos);

        Assert.Equal(SeloResiduo.Provavel, Achar(r, $@"{PF}\7-Zip")!.Selo);
        Assert.Contains("F9", Achar(r, $@"{PF}\7-Zip")!.Regra);
        Assert.Equal(SeloResiduo.Provavel, Achar(r, @"C:\ProgramData\7-Zip")!.Selo);
        Assert.Equal(SeloResiduo.Verificar, Achar(r, $@"{AppData}\7-Zip")!.Selo);
        Assert.Contains("F9", Achar(r, @"C:\ProgramData\7-Zip")!.Regra);
    }

    [Fact]
    public void Exatamente_500_MB_nao_rebaixa()
    {
        var r = Varrer(Programa(), new ArquivosFalsos().Pasta(@"C:\ProgramData\7-Zip", 500 * MB));

        Assert.Equal(SeloResiduo.Seguro, Achar(r, @"C:\ProgramData\7-Zip")!.Selo);
    }

    [Fact]
    public void F10_arquivos_de_usuario_viram_verificar_inclusive_no_F1()
    {
        var arquivos = new ArquivosFalsos()
            .Pasta($@"{PF}\7-Zip").Conteudo($@"{PF}\7-Zip", "relatorio.docx")
            .Pasta(@"C:\ProgramData\7-Zip").Conteudo(@"C:\ProgramData\7-Zip", "mundo1.sav")
            .Pasta($@"{AppData}\7-Zip").Conteudo($@"{AppData}\7-Zip", "Saves/");

        var r = Varrer(Programa(), arquivos);

        Assert.Equal(SeloResiduo.Verificar, Achar(r, $@"{PF}\7-Zip")!.Selo); // revisão: F10 vale também para o F1
        Assert.Equal(SeloResiduo.Verificar, Achar(r, @"C:\ProgramData\7-Zip")!.Selo);
        Assert.Equal(SeloResiduo.Verificar, Achar(r, $@"{AppData}\7-Zip")!.Selo);
        Assert.Contains("F10", Achar(r, @"C:\ProgramData\7-Zip")!.Regra);
    }

    [Fact]
    public void Imagens_png_e_txt_nao_contam_como_arquivos_de_usuario()
    {
        var arquivos = new ArquivosFalsos()
            .Pasta(@"C:\ProgramData\7-Zip").Conteudo(@"C:\ProgramData\7-Zip", "icone.png", "licenca.txt", "dados.dat");

        Assert.Equal(SeloResiduo.Seguro, Achar(Varrer(Programa(), arquivos), @"C:\ProgramData\7-Zip")!.Selo);
    }

    [Fact]
    public void Item_dentro_de_outro_item_listado_e_ignorado()
    {
        var arquivos = new ArquivosFalsos().Pasta($@"{PF}\7-Zip").Pasta($@"{PF}\7-Zip\7-Zip");

        var r = Varrer(Programa(), arquivos);

        Assert.Single(r);
    }

    // ------------------------------------------------------------ registro

    [Fact]
    public void R1_chave_uninstall_do_proprio_programa_e_segura()
    {
        var registro = new RegistroFalso().Chave(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\7-Zip");

        var r = Varrer(Programa(), new ArquivosFalsos(), registro);

        var item = Assert.Single(r);
        Assert.Equal(("R1", SeloResiduo.Seguro, TipoResiduo.ChaveRegistro), (item.Regra, item.Selo, item.Tipo));
    }

    [Fact]
    public void R1_respeita_a_visao_de_32_bits()
    {
        var registro = new RegistroFalso().Chave(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\7-Zip");

        var r = Varrer(Programa(origem: OrigemRegistro.MaquinaPrograma32), new ArquivosFalsos(), registro);

        Assert.Contains("WOW6432Node", Assert.Single(r).Caminho);
    }

    [Fact]
    public void R3_R4_R5_R6_chaves_de_configuracao()
    {
        var registro = new RegistroFalso()
            .Chave(@"HKLM\SOFTWARE\7-Zip")                        // R4
            .Chave(@"HKLM\SOFTWARE\Igor Pavlov\7-Zip")             // R3 + R5 (editor fica só com o programa)
            .Chave(@"HKCU\Software\7-Zip Portable")                // R6
            .Chave(@"HKCU\Software\Contoso\Outro")                 // sem relação
            .Chave(@"HKLM\SOFTWARE\Microsoft\7-Zip");              // protegido: nunca

        var r = Varrer(Programa(local: null), new ArquivosFalsos(), registro);

        Assert.Equal(("R4", SeloResiduo.Provavel), (Achar(r, @"HKLM\SOFTWARE\7-Zip")!.Regra, Achar(r, @"HKLM\SOFTWARE\7-Zip")!.Selo));
        Assert.Equal(("R3", SeloResiduo.Provavel), (Achar(r, @"HKLM\SOFTWARE\Igor Pavlov\7-Zip")!.Regra, Achar(r, @"HKLM\SOFTWARE\Igor Pavlov\7-Zip")!.Selo));
        Assert.Equal(("R5", SeloResiduo.Verificar), (Achar(r, @"HKLM\SOFTWARE\Igor Pavlov")!.Regra, Achar(r, @"HKLM\SOFTWARE\Igor Pavlov")!.Selo));
        Assert.Equal(("R6", SeloResiduo.Verificar), (Achar(r, @"HKCU\Software\7-Zip Portable")!.Regra, Achar(r, @"HKCU\Software\7-Zip Portable")!.Selo));
        Assert.Null(Achar(r, @"HKCU\Software\Contoso\Outro"));
        Assert.Null(Achar(r, @"HKLM\SOFTWARE\Microsoft\7-Zip"));
    }

    [Fact]
    public void R5_nao_oferece_a_chave_do_editor_se_ha_outros_produtos_dentro()
    {
        var registro = new RegistroFalso()
            .Chave(@"HKLM\SOFTWARE\Igor Pavlov\7-Zip")
            .Chave(@"HKLM\SOFTWARE\Igor Pavlov\FAR");

        var r = Varrer(Programa(local: null), new ArquivosFalsos(), registro);

        Assert.NotNull(Achar(r, @"HKLM\SOFTWARE\Igor Pavlov\7-Zip"));
        Assert.Null(Achar(r, @"HKLM\SOFTWARE\Igor Pavlov"));
    }

    [Fact]
    public void Chave_do_editor_generico_nao_e_oferecida_mas_a_do_programa_sim()
    {
        var programa = Programa("Chrome", "Google LLC", "Chrome", null);
        var registro = new RegistroFalso().Chave(@"HKCU\Software\Google\Chrome");

        var r = Varrer(programa, new ArquivosFalsos(), registro);

        Assert.NotNull(Achar(r, @"HKCU\Software\Google\Chrome"));
        Assert.Null(Achar(r, @"HKCU\Software\Google"));
    }

    [Fact]
    public void Visao_de_32_bits_aparece_como_WOW6432Node()
    {
        var registro = new RegistroFalso().Chave(@"HKLM\SOFTWARE\WOW6432Node\7-Zip");

        var r = Varrer(Programa(), new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip"), registro);

        Assert.NotNull(Achar(r, @"HKLM\SOFTWARE\WOW6432Node\7-Zip"));
    }

    [Fact]
    public void R2_app_paths_seguro_se_o_exe_sumiu_e_verificar_se_ainda_existe()
    {
        var caminhoChave = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\7zFM.exe";
        var registro = new RegistroFalso().Chave(caminhoChave, ("", @"C:\Program Files\7-Zip\7zFM.exe"));

        var sumiu = Varrer(Programa(), new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip"), registro);
        var existe = Varrer(Programa(), new ArquivosFalsos().Arquivo(@"C:\Program Files\7-Zip\7zFM.exe"), registro);

        Assert.Equal(SeloResiduo.Seguro, Achar(sumiu, caminhoChave)!.Selo);
        Assert.Equal(SeloResiduo.Verificar, Achar(existe, caminhoChave)!.Selo);
    }

    [Fact]
    public void R2_ignora_app_paths_de_exe_fora_da_pasta_do_programa()
    {
        var caminhoChave = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\outro.exe";
        var registro = new RegistroFalso().Chave(caminhoChave, ("", @"C:\Program Files\Outro\outro.exe"));

        Assert.Null(Achar(Varrer(Programa(), new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip"), registro), caminhoChave));
    }

    [Fact]
    public void R7_chave_com_valor_apontando_para_a_pasta_do_programa()
    {
        var registro = new RegistroFalso().Chave(@"HKLM\SOFTWARE\Contoso", ("Caminho", @"C:\Program Files\7-Zip\bin\x.dll"));

        var r = Varrer(Programa(), new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip"), registro);

        var item = Achar(r, @"HKLM\SOFTWARE\Contoso")!;
        Assert.Equal(("R7", SeloResiduo.Verificar), (item.Regra, item.Selo));
    }

    private const string Run = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Aprovado = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    [Fact]
    public void R8_valor_de_inicializacao_de_exe_que_sumiu_e_provavel_com_o_StartupApproved()
    {
        var registro = new RegistroFalso()
            .Chave(Run, ("Discord", @"""C:\Users\maria\AppData\Local\Discord\Update.exe"" --processStart Discord.exe"), ("Outro", @"C:\Outro\o.exe"))
            .Chave(Aprovado, ("Discord", new byte[] { 2, 0, 0, 0 }));
        var local = $@"{Local}\Discord";

        var r = Varrer(Programa("Discord", "Discord Inc.", "Discord", local), new ArquivosFalsos().Pasta(local), registro);

        var valores = r.Where(x => x.Tipo == TipoResiduo.ValorRegistro).ToArray();
        Assert.Equal(2, valores.Length);
        Assert.All(valores, v => Assert.Equal((SeloResiduo.Provavel, "Discord"), (v.Selo, v.NomeValor)));
        Assert.Contains(valores, v => v.Chave!.Caminho.EndsWith(@"\Run", StringComparison.Ordinal) && !v.Chave.Caminho.Contains("StartupApproved"));
        Assert.Contains(valores, v => v.Chave!.Caminho.Contains("StartupApproved"));
        Assert.DoesNotContain(valores, v => v.NomeValor == "Outro");
    }

    [Fact]
    public void R8_se_o_exe_ainda_existe_vira_verificar()
    {
        var registro = new RegistroFalso().Chave(Run, ("Discord", @"C:\Users\maria\AppData\Local\Discord\Update.exe"));
        var local = $@"{Local}\Discord";
        var arquivos = new ArquivosFalsos().Pasta(local).Arquivo($@"{local}\Update.exe");

        var r = Varrer(Programa("Discord", "Discord Inc.", "Discord", local), arquivos, registro);

        Assert.Equal(SeloResiduo.Verificar, Assert.Single(r, x => x.Tipo == TipoResiduo.ValorRegistro).Selo);
    }

    [Fact]
    public void Programa_sem_pasta_de_referencia_nao_gera_resultados_de_caminho()
    {
        var registro = new RegistroFalso().Chave(Run, ("Algo", @"C:\Qualquer\a.exe"));

        // Sem InstallLocation e sem ícone: não há "pasta do programa" para comparar.
        var r = Varrer(Programa(local: null), new ArquivosFalsos(), registro);

        Assert.DoesNotContain(r, x => x.Tipo == TipoResiduo.ValorRegistro);
    }

    [Fact]
    public void Pasta_do_programa_derivada_do_icone_serve_de_referencia_mas_nao_vira_F1()
    {
        var registro = new RegistroFalso().Chave(Run, ("Foo", @"C:\Program Files\FooApp\foo.exe"));
        var programa = Programa("Foo Studio", "Contoso", "FooStudio", null, @"""C:\Program Files\FooApp\bin\foo.exe"",0");
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\FooApp\bin");

        var r = Varrer(programa, arquivos, registro);

        Assert.Equal(SeloResiduo.Provavel, Assert.Single(r, x => x.Tipo == TipoResiduo.ValorRegistro).Selo);
        Assert.DoesNotContain(r, x => x.Regra == "F1");
    }

    [Fact]
    public void Ordenacao_pastas_antes_do_registro_e_seguros_primeiro()
    {
        var registro = new RegistroFalso().Chave(@"HKLM\SOFTWARE\7-Zip");
        var arquivos = new ArquivosFalsos().Pasta(@"C:\Program Files\7-Zip").Pasta($@"{AppData}\7-Zip");

        var r = Varrer(Programa(), arquivos, registro);

        Assert.Equal([TipoResiduo.Pasta, TipoResiduo.Pasta, TipoResiduo.ChaveRegistro], r.Select(x => x.Tipo));
        Assert.Equal(SeloResiduo.Seguro, r[0].Selo);
    }

    [Theory]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft\Windows\CurrentVersion\Run", true)]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true)]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", true)]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft\Windows\CurrentVersion\RunOnce", false)]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Foo", false)]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"", false)]
    public void So_valores_de_inicializacao_podem_ser_apagados(RaizRegistro raiz, VisaoRegistro visao, string caminho, bool esperado) =>
        Assert.Equal(esperado, ListaProtecao.PermiteApagarValor(raiz, visao, caminho));
}
