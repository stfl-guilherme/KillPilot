namespace KillPilot.Core.Residuos;

/// <summary>
/// Nomes que nunca casam sozinhos com um programa (docs/RESIDUOS.md, seção 5).
/// Aparecem só como pasta-contêiner ("Editor\Programa") ou como o próprio InstallLocation.
/// </summary>
public static class NomesGenericos
{
    private static readonly HashSet<string> Lista = new(StringComparer.Ordinal)
    {
        // Editores com vários produtos
        "microsoft", "google", "adobe", "mozilla", "intel", "nvidia", "nvidiacorporation", "amd",
        // Pastas comuns
        "commonfiles", "update", "updates", "updater", "data", "cache", "logs", "log", "temp", "tmp",
        "config", "settings", "shared", "plugins", "packages",
        // Acréscimos da implementação
        "windows", "programs", "program", "apps", "app", "common", "bin", "lib", "local", "roaming",
        // Acréscimos da revisão independente
        "launcher", "client", "server", "service", "services", "tools", "tool", "helper", "resources", "assets", "support",
        "framework", "runtime", "redist", "redistributable", "driver", "drivers", "system", "install", "installer", "setup",
        "sdk", "crashdumps", "diagnostics", "downloads", "oracle",
        // Fabricantes e plataformas com vários produtos (2ª revisão externa)
        "apple", "logitech", "razer", "realtek", "corsair", "asus", "dell", "lenovo", "valve", "ubisoft", "epicgames", "riotgames",
        "jetbrains", "autodesk", "games", "documents", "users", "default",
    };

    public const int TamanhoMinimo = 4;

    /// <summary>Só a lista (sem a regra do tamanho mínimo): "VLC" não é genérico, "Games" é.</summary>
    public static bool EstaNaLista(string compacto) => Lista.Contains(compacto);

    /// <param name="compacto">Forma compacta do nome (ver <see cref="Normalizador.Compacto"/>).</param>
    public static bool EhGenerico(string compacto) =>
        compacto.Length < TamanhoMinimo || Lista.Contains(compacto);
}
