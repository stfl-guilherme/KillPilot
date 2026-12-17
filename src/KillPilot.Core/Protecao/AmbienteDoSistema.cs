namespace KillPilot.Core.Protecao;

/// <summary>
/// As pastas do sistema que as regras usam. Separado para os testes poderem usar caminhos
/// falsos (nada aqui toca o disco).
/// </summary>
public sealed record AmbienteDoSistema(
    string PastaWindows,
    string ProgramFiles,
    string ProgramFilesX86,
    string ProgramData,
    string PerfilDoUsuario,
    string AppDataRoaming,
    string AppDataLocal)
{
    public string RaizDeUsuarios => Path.GetDirectoryName(PerfilDoUsuario.TrimEnd('\\')) ?? PerfilDoUsuario;

    public string AppDataLocalLow => Path.Combine(Path.GetDirectoryName(AppDataLocal.TrimEnd('\\')) ?? AppDataLocal, "LocalLow");

    public string MenuIniciarComum => Path.Combine(ProgramData, "Microsoft", "Windows", "Start Menu", "Programs");

    public string MenuIniciarUsuario => Path.Combine(AppDataRoaming, "Microsoft", "Windows", "Start Menu", "Programs");

    public static AmbienteDoSistema Atual()
    {
        static string Pasta(Environment.SpecialFolder pasta) => Environment.GetFolderPath(pasta);

        var x86 = Pasta(Environment.SpecialFolder.ProgramFilesX86);
        var pf = Pasta(Environment.SpecialFolder.ProgramFiles);
        return new AmbienteDoSistema(
            PastaWindows: Pasta(Environment.SpecialFolder.Windows),
            ProgramFiles: pf,
            ProgramFilesX86: string.IsNullOrEmpty(x86) ? pf : x86,
            ProgramData: Pasta(Environment.SpecialFolder.CommonApplicationData),
            PerfilDoUsuario: Pasta(Environment.SpecialFolder.UserProfile),
            AppDataRoaming: Pasta(Environment.SpecialFolder.ApplicationData),
            AppDataLocal: Pasta(Environment.SpecialFolder.LocalApplicationData));
    }
}
