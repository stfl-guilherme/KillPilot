using KillPilot.Core.Protecao;

namespace KillPilot.Tests;

/// <summary>
/// Casos achados na revisão independente. O diretório corrente é fixado numa pasta NÃO protegida: antes, o caso
/// "raiz" só passava por acaso, porque o diretório corrente dos testes ficava dentro de Documents (protegido).
/// </summary>
[Collection("DiretorioCorrente")]
public sealed class ProtecaoRevisaoTests : IDisposable
{
    private static readonly AmbienteDoSistema Ambiente = new(
        PastaWindows: @"C:\Windows", ProgramFiles: @"C:\Program Files", ProgramFilesX86: @"C:\Program Files (x86)",
        ProgramData: @"C:\ProgramData", PerfilDoUsuario: @"C:\Users\maria",
        AppDataRoaming: @"C:\Users\maria\AppData\Roaming", AppDataLocal: @"C:\Users\maria\AppData\Local");

    private static readonly ListaProtecao Lista = new(Ambiente);
    private readonly string _anterior = Environment.CurrentDirectory;
    private readonly string _livre = Directory.CreateTempSubdirectory("kp-cwd-").FullName;

    public ProtecaoRevisaoTests() => Environment.CurrentDirectory = _livre;

    public void Dispose()
    {
        Environment.CurrentDirectory = _anterior;
        Directory.Delete(_livre, recursive: true);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:")]                                // "C:" = diretório corrente da unidade
    [InlineData(@"C:\Windows\")]
    [InlineData(@"\\?\C:\Windows\System32")]
    [InlineData(@"\\.\C:\Windows")]
    [InlineData(@"\\servidor\pasta")]
    [InlineData(@"C:\Program Files\..\Windows")]
    [InlineData(@"C:\Users\outro")]                    // perfil de OUTRO usuário
    [InlineData(@"C:\Users\outro\Documents\x")]
    [InlineData(@"C:\Users\outro\AppData")]
    [InlineData(@"C:\Users\Public")]
    [InlineData(@"D:\Windows\System32")]               // outro disco
    [InlineData(@"D:\$Recycle.Bin")]
    [InlineData(@"D:\System Volume Information")]
    [InlineData(@"C:\Program Files\NVIDIA Corporation\x")]
    [InlineData(@"C:\Program Files (x86)\Windows Kits")]
    public void Caminhos_perigosos_sao_protegidos_com_cwd_livre(string caminho) =>
        Assert.True(Lista.EhCaminhoProtegido(caminho), caminho);

    [Fact]
    public void Nome_curto_8_3_e_expandido()
    {
        // PROGRA~1 só existe onde o 8.3 está ligado; se não existir, o teste não tem o que provar.
        var curto = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows)[..3], "PROGRA~1");
        Assert.SkipUnless(Directory.Exists(curto), "8.3 desligado neste volume");
        var real = new ListaProtecao(AmbienteDoSistema.Atual());
        Assert.True(real.EhCaminhoProtegido(curto));
    }

    [Theory]
    [InlineData("HKCU", @"Environment")]
    [InlineData("HKCU", @"Control Panel\Desktop")]
    [InlineData("HKCU", @"Keyboard Layout")]
    [InlineData("HKCU", @"AppEvents")]
    [InlineData("HKLM", @"SOFTWARE\Clients\Mail")]
    [InlineData("HKLM", @"SOFTWARE\RegisteredApplications")]
    [InlineData("HKLM", @"SOFTWARE\ODBC")]
    public void Chaves_do_sistema_sao_protegidas(string raiz, string caminho) =>
        Assert.True(Lista.EhChaveProtegida(raiz == "HKCU" ? RaizRegistro.CurrentUser : RaizRegistro.LocalMachine, VisaoRegistro.Visao64, caminho));

    [Fact]
    public void Programa_comum_continua_liberado()
    {
        Assert.False(Lista.EhCaminhoProtegido(@"C:\Program Files\7-Zip"));
        Assert.False(Lista.EhCaminhoProtegido(@"C:\Users\maria\AppData\Roaming\7-Zip"));
        Assert.False(Lista.EhCaminhoProtegido(@"D:\Jogos\Foo"));
    }
}
