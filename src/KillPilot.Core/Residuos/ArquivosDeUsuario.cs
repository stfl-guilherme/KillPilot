namespace KillPilot.Core.Residuos;

/// <summary>Regra F10: a pasta tem arquivos do usuário (documentos, vídeos, saves...)? Ver docs/RESIDUOS.md, 3.4.</summary>
public static class ArquivosDeUsuario
{
    public const int Profundidade = 3;
    public const int MaximoDeEntradas = 5000;

    private static readonly HashSet<string> Extensoes = new(StringComparer.OrdinalIgnoreCase)
    {
        // documentos
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".pdf", ".odt", ".ods", ".odp", ".rtf", ".csv",
        // imagens de câmera e edição (de propósito sem png, gif, ico, svg e bmp: são comuns em recursos de programas)
        ".jpg", ".jpeg", ".heic", ".cr2", ".nef", ".arw", ".dng", ".psd",
        // vídeos
        ".mp4", ".mkv", ".avi", ".mov", ".wmv",
        // áudio
        ".mp3", ".flac", ".m4a",
        // saves de jogos
        ".sav", ".save", ".sl2", ".savegame", ".rpgsave", ".wld",
        // bancos de dados, e-mail, cofres de senha, discos virtuais e certificados (dado do usuário em ProgramData/AppData)
        ".pst", ".ost", ".kdbx", ".kdb", ".sqlite", ".sqlite3", ".sql", ".mdf", ".ldf", ".ibd", ".vhd", ".vhdx", ".vmdk", ".pfx", ".p12", ".key",
    };

    private static readonly HashSet<string> PastasDeUsuario = new(StringComparer.OrdinalIgnoreCase)
    {
        "saves", "save", "savegames", "save games", "worlds", "documents", "projects", "my games",
    };

    public static bool Contem(IEnumerable<EntradaDeDisco> entradas) =>
        entradas.Any(e => e.EhPasta ? PastasDeUsuario.Contains(e.Nome) : Extensoes.Contains(Path.GetExtension(e.Nome)));
}
