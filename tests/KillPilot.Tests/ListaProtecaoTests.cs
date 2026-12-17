using KillPilot.Core.Protecao;

namespace KillPilot.Tests;

public class ListaProtecaoTests
{
    // Caminhos falsos: a lista não toca o disco.
    private static readonly AmbienteDoSistema Ambiente = new(
        PastaWindows: @"C:\Windows",
        ProgramFiles: @"C:\Program Files",
        ProgramFilesX86: @"C:\Program Files (x86)",
        ProgramData: @"C:\ProgramData",
        PerfilDoUsuario: @"C:\Users\maria",
        AppDataRoaming: @"C:\Users\maria\AppData\Roaming",
        AppDataLocal: @"C:\Users\maria\AppData\Local");

    private static readonly ListaProtecao Lista = new(Ambiente);

    [Theory]
    // Windows e System32
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts")]
    [InlineData(@"C:\Windows\System32\DriverStore\FileRepository\x")]
    [InlineData(@"c:\WINDOWS\system32")] // maiúsculas e minúsculas
    [InlineData(@"C:\Windows\")]         // barra no fim
    // raízes de Program Files e ProgramData
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Program Files (x86)")]
    [InlineData(@"C:\ProgramData")]
    // perfil inteiro e pastas conhecidas (e o que está dentro delas)
    [InlineData(@"C:\Users\maria")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Users\maria\Documents")]
    [InlineData(@"C:\Users\maria\Documents\Meu Jogo\saves")]
    [InlineData(@"C:\Users\maria\Desktop")]
    [InlineData(@"C:\Users\maria\Downloads\instalador.exe")]
    [InlineData(@"C:\Users\maria\Pictures")]
    [InlineData(@"C:\Users\maria\Saved Games")]
    [InlineData(@"C:\Users\maria\OneDrive\Fotos")]
    [InlineData(@"C:\Users\maria\AppData")]
    [InlineData(@"C:\Users\maria\AppData\Roaming")]
    [InlineData(@"C:\Users\maria\AppData\Local")]
    [InlineData(@"C:\Users\maria\AppData\LocalLow")]
    [InlineData(@"C:\Users\maria\AppData\Local\Programs")]
    // componentes da Microsoft
    [InlineData(@"C:\Program Files\WindowsApps\Algo_1.0")]
    [InlineData(@"C:\Program Files\Windows Defender")]
    [InlineData(@"C:\Program Files\Common Files\Microsoft Shared")]
    [InlineData(@"C:\Program Files (x86)\Microsoft\Edge\Application")]
    [InlineData(@"C:\Program Files\dotnet\shared")]
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Caches")]
    [InlineData(@"C:\ProgramData\Microsoft")]
    [InlineData(@"C:\Users\maria\AppData\Local\Microsoft\Edge")]
    [InlineData(@"C:\Users\maria\AppData\Roaming\Microsoft\Windows\Recent")]
    // raiz do disco e pastas especiais do disco
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:\$Recycle.Bin")]
    [InlineData(@"C:\System Volume Information")]
    // inválidos: na dúvida, protege
    [InlineData(@"")]
    [InlineData(@"   ")]
    [InlineData(@"relativo\caminho")]
    [InlineData(@"\\servidor\compartilhamento\pasta")]
    public void Caminho_protegido(string caminho) =>
        Assert.True(Lista.EhCaminhoProtegido(caminho), $"deveria estar protegido: '{caminho}'");

    [Theory]
    [InlineData(@"C:\Program Files\7-Zip")]
    [InlineData(@"C:\Program Files (x86)\Notepad++")]
    [InlineData(@"C:\Program Files\VideoLAN\VLC")]
    [InlineData(@"C:\ProgramData\Foo")]
    [InlineData(@"C:\Users\maria\AppData\Local\Discord")]
    [InlineData(@"C:\Users\maria\AppData\Roaming\discord")]
    [InlineData(@"C:\Users\maria\AppData\Local\Programs\Foo")]
    [InlineData(@"C:\Program Files\Microsoft Visual Studio")] // só a pasta "Microsoft" exata é protegida
    [InlineData(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\7-Zip")]
    [InlineData(@"C:\Users\maria\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Discord Inc")]
    [InlineData(@"D:\Jogos\Foo")]
    [InlineData(@"C:\Windowsish\Foo")] // prefixo parecido não é a pasta do Windows
    public void Caminho_liberado(string caminho) =>
        Assert.False(Lista.EhCaminhoProtegido(caminho), $"deveria estar liberado: '{caminho}'");

    // Componentes pedidos pelo dono do projeto, nas duas raízes de Program Files.
    [Theory]
    [InlineData(@"Common Files\Microsoft Shared")]
    [InlineData(@"Common Files\Microsoft Shared\ink")]
    [InlineData(@"Common Files\System")]
    [InlineData(@"Common Files\System\ado")]
    [InlineData(@"dotnet")]
    [InlineData(@"dotnet\shared\Microsoft.NETCore.App")]
    [InlineData(@"PowerShell")]
    [InlineData(@"PowerShell\7")]
    [InlineData(@"WindowsPowerShell\Modules")]
    [InlineData(@"Reference Assemblies\Microsoft")]
    [InlineData(@"MSBuild\Microsoft")]
    [InlineData(@"Internet Explorer")]
    [InlineData(@"Microsoft\Edge")]
    [InlineData(@"Microsoft\Edge\Application")]
    [InlineData(@"Microsoft\EdgeCore")]
    [InlineData(@"Microsoft\EdgeWebView\Application")]
    public void Componentes_da_Microsoft_sao_protegidos_nas_duas_raizes_de_Program_Files(string relativo)
    {
        Assert.True(Lista.EhCaminhoProtegido(@"C:\Program Files\" + relativo), @"C:\Program Files\" + relativo);
        Assert.True(Lista.EhCaminhoProtegido(@"C:\Program Files (x86)\" + relativo), @"C:\Program Files (x86)\" + relativo);
    }

    [Theory]
    [InlineData(@"Microsoft Visual Studio")]
    [InlineData(@"Microsoft Office Tools")]
    [InlineData(@"PowerShellTools")]
    [InlineData(@"Dotnetty")]
    [InlineData(@"Common Files Extras")]
    public void Pastas_de_nome_parecido_nao_sao_protegidas(string relativo)
    {
        Assert.False(Lista.EhCaminhoProtegido(@"C:\Program Files\" + relativo), relativo);
        Assert.False(Lista.EhCaminhoProtegido(@"C:\Program Files (x86)\" + relativo), relativo);
    }

    [Theory]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SYSTEM")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SYSTEM\CurrentControlSet\Services\Foo")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SAM")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Classes\.txt")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Policies\Microsoft")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SOFTWARE")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SOFTWARE\Microsoft")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Classes")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"")]
    // entradas inválidas ou impossíveis: protege
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao32, @"Software\Foo")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SYSTEM\Foo")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\\Foo")]
    public void Chave_protegida(RaizRegistro raiz, VisaoRegistro visao, string caminho) =>
        Assert.True(Lista.EhChaveProtegida(raiz, visao, caminho), $"deveria estar protegida: {raiz} {visao} '{caminho}'");

    [Theory]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\7-Zip")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Igor Pavlov\7-Zip")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SOFTWARE\Notepad++")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Discord")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\7-Zip")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{GUID}")]
    [InlineData(RaizRegistro.CurrentUser, VisaoRegistro.Visao64, @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Discord")]
    [InlineData(RaizRegistro.LocalMachine, VisaoRegistro.Visao64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\7zFM.exe")]
    public void Chave_liberada(RaizRegistro raiz, VisaoRegistro visao, string caminho) =>
        Assert.False(Lista.EhChaveProtegida(raiz, visao, caminho), $"deveria estar liberada: {raiz} {visao} '{caminho}'");

    [Fact]
    public void Visao_de_32_bits_vira_WOW6432Node() =>
        Assert.Equal(
            @"HKLM\SOFTWARE\WOW6432Node\Notepad++",
            ListaProtecao.CaminhoLogico(RaizRegistro.LocalMachine, VisaoRegistro.Visao32, @"SOFTWARE\Notepad++"));
}
