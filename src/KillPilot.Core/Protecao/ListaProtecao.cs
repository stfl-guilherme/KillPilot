namespace KillPilot.Core.Protecao;

public enum RaizRegistro
{
    LocalMachine,
    CurrentUser,
}

public enum VisaoRegistro
{
    /// <summary>Visão nativa (64 bits).</summary>
    Visao64,

    /// <summary>Visão de 32 bits (WOW6432Node), só existe em HKLM\SOFTWARE.</summary>
    Visao32,
}

/// <summary>
/// Lista de proteção FIXA no código. A interface não tem como desligá-la ou editá-la.
/// Tudo que for apagar ou mover algo deve perguntar aqui primeiro.
///
/// Dois tipos de proteção:
///  - "exato": o próprio item e todo ANCESTRAL dele (apagar o pai levaria o item junto);
///  - "árvore": o item e TUDO que está dentro dele.
/// </summary>
public sealed class ListaProtecao
{
    private static readonly StringComparison Comparacao = StringComparison.OrdinalIgnoreCase;

    /// <summary>Componentes do Windows que ficam em Arquivos de Programas.</summary>
    private static readonly string[] PastasDoSistemaEmProgramFiles =
    [
        "WindowsApps", "Windows Defender", "Windows Defender Advanced Threat Protection", "Windows Mail",
        "Windows Media Player", "Windows NT", "Windows Photo Viewer", "Windows Portable Devices",
        "Windows Security", "WindowsPowerShell", "Common Files", "Internet Explorer", "ModifiableWindowsApps",
        "Microsoft Update Health Tools", "dotnet", "PowerShell", "MSBuild", "Reference Assemblies", "Microsoft",
        "Windows Kits", "NVIDIA Corporation", "Intel", "AMD", "Microsoft SDKs",
    ];

    /// <summary>Na raiz de cada disco.</summary>
    private static readonly string[] PastasNaRaizDoDisco =
    [
        "$Recycle.Bin", "System Volume Information", "Recovery", "Boot", "EFI", "PerfLogs", "Config.Msi", "$WinREAgent",
    ];

    private static readonly string[] PastasConhecidasDoPerfil =
    [
        "Desktop", "Documents", "Downloads", "Music", "Pictures", "Videos", "Favorites", "Links", "Contacts",
        "Saved Games", "Searches", "3D Objects", "OneDrive",
    ];

    private readonly string[] _arvores;
    private readonly string[] _exatos;
    private readonly string[] _arvoresMicrosoft;
    private readonly string[] _excecoesDaArvoreMicrosoft;

    public ListaProtecao(AmbienteDoSistema ambiente)
    {
        var arvores = new List<string> { ambiente.PastaWindows };
        foreach (var raiz in new[] { ambiente.ProgramFiles, ambiente.ProgramFilesX86 }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // "Microsoft" tem tratamento próprio (exceção do Menu Iniciar não vale em Program Files, mas é inofensiva).
            arvores.AddRange(PastasDoSistemaEmProgramFiles.Select(n => Path.Combine(raiz, n)));
        }

        foreach (var nome in PastasConhecidasDoPerfil)
        {
            arvores.Add(Path.Combine(ambiente.PerfilDoUsuario, nome));
        }

        _arvores = arvores.Select(Normalizar).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        // "Microsoft" dentro de ProgramData e de AppData: protegido, menos as pastas do Menu Iniciar.
        _arvoresMicrosoft =
        [
            Normalizar(Path.Combine(ambiente.ProgramData, "Microsoft")),
            Normalizar(Path.Combine(ambiente.AppDataRoaming, "Microsoft")),
            Normalizar(Path.Combine(ambiente.AppDataLocal, "Microsoft")),
            Normalizar(Path.Combine(ambiente.AppDataLocalLow, "Microsoft")),
        ];
        _excecoesDaArvoreMicrosoft = [Normalizar(ambiente.MenuIniciarComum), Normalizar(ambiente.MenuIniciarUsuario)];

        var exatos = new List<string>
        {
            ambiente.ProgramFiles,
            ambiente.ProgramFilesX86,
            ambiente.ProgramData,
            ambiente.PerfilDoUsuario,
            ambiente.RaizDeUsuarios,
            ambiente.AppDataRoaming,
            ambiente.AppDataLocal,
            ambiente.AppDataLocalLow,
            Path.Combine(ambiente.AppDataLocal, "Programs"),
            Path.Combine(ambiente.ProgramData, "Package Cache"),
            ambiente.MenuIniciarComum,
            ambiente.MenuIniciarUsuario,
            Path.Combine(ambiente.ProgramData, "Microsoft", "Windows", "Start Menu"),
            Path.Combine(ambiente.AppDataRoaming, "Microsoft", "Windows", "Start Menu"),
            Path.Combine(ambiente.RaizDeUsuarios, "Public"),
            Path.Combine(ambiente.RaizDeUsuarios, "Default"),
        };
        var raizDoDisco = Path.GetPathRoot(ambiente.PastaWindows) ?? @"C:\";
        exatos.AddRange(PastasNaRaizDoDisco.Select(n => Path.Combine(raizDoDisco, n)));
        _exatos = exatos.Select(Normalizar).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _raizDoDisco = Normalizar(raizDoDisco);
        _raizDeUsuarios = Normalizar(ambiente.RaizDeUsuarios);
    }

    private readonly string _raizDoDisco;
    private readonly string _raizDeUsuarios;

    /// <summary>Pastas do sistema que, em QUALQUER disco, nunca podem ser tocadas (D:\Windows, D:\$Recycle.Bin...).</summary>
    private static readonly string[] ArvoresEmQualquerDisco =
        ["Windows", "$Recycle.Bin", "System Volume Information", "Recovery", "Boot", "EFI", "Config.Msi", "$WinREAgent"];

    /// <summary>
    /// Verdadeiro se o caminho (arquivo ou pasta) NÃO pode ser apagado nem movido.
    /// Caminhos vazios, relativos, de rede ou de dispositivo ("\\?\", "\\.\", "\\servidor\") são tratados como
    /// protegidos (na dúvida, protege). Nomes curtos 8.3 (PROGRA~1) são expandidos e o caminho expandido também é conferido.
    /// </summary>
    public bool EhCaminhoProtegido(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || !Path.IsPathRooted(caminho))
        {
            return true;
        }

        // "C:" e "C:pasta" são relativos ao diretório corrente DAQUELA unidade: nunca aceitar.
        if (caminho.Length >= 2 && caminho[1] == ':' && (caminho.Length == 2 || caminho[2] is not ('\\' or '/')))
        {
            return true;
        }

        string p;
        try
        {
            p = Normalizar(caminho);
        }
        catch (ArgumentException)
        {
            return true;
        }

        // Rede e dispositivo: nunca. (Também fecha "\\?\C:\Windows\System32", que o texto não reconheceria.)
        if (p.StartsWith(@"\\", Comparacao))
        {
            return true;
        }

        if (ChecarProtegido(p))
        {
            return true;
        }

        var longo = ExpandirNomesCurtos(p);
        return longo is not null && !string.Equals(longo, p, Comparacao) && ChecarProtegido(longo);
    }

    private bool ChecarProtegido(string p)
    {
        // Raiz de qualquer disco.
        if (Path.GetPathRoot(p) is { } raiz && string.Equals(Normalizar(raiz), p, Comparacao))
        {
            return true;
        }

        // Pastas de sistema na raiz de QUALQUER disco; e, no disco do Windows, o que já estava listado.
        var semRaiz = p[(Path.GetPathRoot(p)?.Length ?? 0)..];
        var primeiro = semRaiz.Split('\\', 2)[0];
        if (ArvoresEmQualquerDisco.Contains(primeiro, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        // Perfis de TODOS os usuários (não só o atual): a pasta do perfil, AppData e as pastas conhecidas.
        if (EstritamenteDentro(p, _raizDeUsuarios))
        {
            var dentroDeUsuarios = p[(_raizDeUsuarios.Length + 1)..].Split('\\');
            if (dentroDeUsuarios.Length == 1)
            {
                return true; // C:\Users\<qualquer>
            }

            var segundo = dentroDeUsuarios[1];
            if (PastasConhecidasDoPerfil.Contains(segundo, StringComparer.OrdinalIgnoreCase)
                || segundo.StartsWith("OneDrive", Comparacao)
                || (dentroDeUsuarios.Length == 2 && string.Equals(segundo, "AppData", Comparacao))
                || (dentroDeUsuarios.Length == 3 && string.Equals(segundo, "AppData", Comparacao)
                    && dentroDeUsuarios[2] is { } s && (s.Equals("Local", Comparacao) || s.Equals("Roaming", Comparacao) || s.Equals("LocalLow", Comparacao))))
            {
                return true;
            }
        }

        if (_arvores.Any(a => IgualOuDentro(p, a)))
        {
            return true;
        }

        if (_arvoresMicrosoft.Any(a => IgualOuDentro(p, a)) && !_excecoesDaArvoreMicrosoft.Any(e => EstritamenteDentro(p, e)))
        {
            return true;
        }

        // Exato: o próprio item ou qualquer ancestral dele.
        return _exatos.Any(e => IgualOuDentro(e, p)) || IgualOuDentro(_raizDoDisco, p);
    }

    // ---------------------------------------------------------------- registro

    private static readonly string[] ChavesExatas =
    [
        @"HKLM", @"HKCU", @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\WOW6432Node", @"HKLM\SYSTEM", @"HKCU\Software",
    ];

    private static readonly string[] ArvoresDeChaves =
    [
        @"HKLM\SYSTEM", @"HKLM\SAM", @"HKLM\SECURITY", @"HKLM\HARDWARE", @"HKLM\BCD00000000",
        @"HKLM\SOFTWARE\Classes", @"HKLM\SOFTWARE\Policies", @"HKLM\SOFTWARE\WOW6432Node\Classes", @"HKLM\SOFTWARE\WOW6432Node\Policies",
        @"HKCU\Software\Classes", @"HKCU\Software\Policies",
        @"HKLM\SOFTWARE\Clients", @"HKLM\SOFTWARE\RegisteredApplications", @"HKLM\SOFTWARE\ODBC",
        @"HKLM\SOFTWARE\WOW6432Node\Clients", @"HKLM\SOFTWARE\WOW6432Node\RegisteredApplications", @"HKLM\SOFTWARE\WOW6432Node\ODBC",
        @"HKCU\Environment", @"HKCU\Control Panel", @"HKCU\Keyboard Layout", @"HKCU\Console",
        @"HKCU\Volatile Environment", @"HKCU\AppEvents", @"HKCU\Network",
    ];

    /// <summary>Software da Microsoft: protegido, menos a chave de cada programa em Uninstall e App Paths.</summary>
    private static readonly string[] ArvoresMicrosoftDeChaves =
    [
        @"HKLM\SOFTWARE\Microsoft", @"HKLM\SOFTWARE\WOW6432Node\Microsoft", @"HKCU\Software\Microsoft",
    ];

    private static readonly string[] SubcaminhosLiberadosDaMicrosoft =
    [
        @"Windows\CurrentVersion\Uninstall", @"Windows\CurrentVersion\App Paths",
    ];

    /// <summary>Verdadeiro se a CHAVE não pode ser apagada (nem exportada para ser apagada).</summary>
    public bool EhChaveProtegida(RaizRegistro raiz, VisaoRegistro visao, string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho))
        {
            return true; // a própria raiz
        }

        var logico = CaminhoLogico(raiz, visao, caminho);
        if (logico is null)
        {
            return true;
        }

        if (ArvoresDeChaves.Any(a => IgualOuDentroDeChave(logico, a)))
        {
            return true;
        }

        foreach (var m in ArvoresMicrosoftDeChaves)
        {
            if (!IgualOuDentroDeChave(logico, m))
            {
                continue;
            }

            var liberada = SubcaminhosLiberadosDaMicrosoft.Any(s =>
                logico.StartsWith($@"{m}\{s}\", Comparacao) && logico.Length > m.Length + s.Length + 2);
            if (!liberada)
            {
                return true;
            }
        }

        // Exato: a própria chave ou qualquer ancestral dela.
        return ChavesExatas.Any(e => IgualOuDentroDeChave(e, logico))
            || ArvoresDeChaves.Any(a => IgualOuDentroDeChave(a, logico))
            || ArvoresMicrosoftDeChaves.Any(a => IgualOuDentroDeChave(a, logico));
    }

    /// <summary>Caminho com a visão de 32 bits expressa como WOW6432Node (ex.: HKLM\SOFTWARE\WOW6432Node\X).</summary>
    public static string? CaminhoLogico(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        var limpo = caminho.Trim().Trim('\\');
        if (limpo.Length == 0 || limpo.Contains(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        var prefixo = raiz == RaizRegistro.LocalMachine ? "HKLM" : "HKCU";
        if (visao == VisaoRegistro.Visao32)
        {
            if (raiz != RaizRegistro.LocalMachine)
            {
                return null;
            }

            const string software = "SOFTWARE";
            if (limpo.Equals(software, Comparacao))
            {
                return @"HKLM\SOFTWARE\WOW6432Node";
            }

            if (!limpo.StartsWith(software + @"\", Comparacao))
            {
                return null;
            }

            limpo = $@"{software}\WOW6432Node\{limpo[(software.Length + 1)..]}";
        }

        return $@"{prefixo}\{limpo}";
    }

    /// <summary>
    /// Valores (não chaves) que podem ser apagados: só os de inicialização automática.
    /// A chave Run em si continua protegida; apagar um valor dela não apaga a chave.
    /// </summary>
    public static bool PermiteApagarValor(RaizRegistro raiz, VisaoRegistro visao, string? caminho)
    {
        var logico = string.IsNullOrWhiteSpace(caminho) ? null : CaminhoLogico(raiz, visao, caminho);
        if (logico is null)
        {
            return false;
        }

        return ChavesDeInicializacao.Any(c => string.Equals(logico, c, Comparacao));
    }

    /// <summary>A lista inteira em texto, só para o usuário VER em Configurações (a interface não altera nada).</summary>
    public IReadOnlyList<string> Resumo() =>
    [
        .. _arvores.Order(StringComparer.OrdinalIgnoreCase).Select(p => $"Pasta, com tudo dentro: {p}"),
        .. _exatos.Order(StringComparer.OrdinalIgnoreCase).Select(p => $"Pasta (e as de cima): {p}"),
        .. ChavesExatas.Order(StringComparer.OrdinalIgnoreCase).Select(k => $"Chave de registro (e as de cima): {k}"),
        .. ArvoresDeChaves.Order(StringComparer.OrdinalIgnoreCase).Select(k => $"Chave de registro, com tudo dentro: {k}"),
        .. ArvoresMicrosoftDeChaves.Order(StringComparer.OrdinalIgnoreCase).Select(k => $"Chave da Microsoft, com tudo dentro: {k}"),
    ];

    private static readonly string[] ChavesDeInicializacao =
    [
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32",
    ];

    // ---------------------------------------------------------------- utilidades

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetLongPathNameW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathName(string curto, System.Text.StringBuilder longo, uint tamanho);

    /// <summary>Expande nomes 8.3 (C:\PROGRA~1 vira C:\Program Files). Só funciona para caminhos que existem; senão devolve null.</summary>
    private static string? ExpandirNomesCurtos(string caminho)
    {
        var saida = new System.Text.StringBuilder(1024);
        var n = GetLongPathName(caminho, saida, (uint)saida.Capacity);
        return n > 0 && n < saida.Capacity ? Normalizar(saida.ToString()) : null;
    }

    private static string Normalizar(string caminho)
    {
        var completo = Path.GetFullPath(caminho);
        var raiz = Path.GetPathRoot(completo);
        return completo.Length > (raiz?.Length ?? 0) ? completo.TrimEnd('\\', '/') : completo;
    }

    /// <summary>True se <paramref name="p"/> é <paramref name="pai"/> ou está dentro dele.</summary>
    private static bool IgualOuDentro(string p, string pai) =>
        string.Equals(p, pai, Comparacao) || EstritamenteDentro(p, pai);

    private static bool EstritamenteDentro(string p, string pai)
    {
        var prefixo = pai.EndsWith('\\') ? pai : pai + @"\";
        return p.StartsWith(prefixo, Comparacao) && p.Length > prefixo.Length;
    }

    private static bool IgualOuDentroDeChave(string p, string pai) =>
        string.Equals(p, pai, Comparacao) || p.StartsWith(pai + @"\", Comparacao);
}
