namespace KillPilot.Core.Programas;

/// <summary>De qual chave Uninstall o programa foi lido.</summary>
public enum OrigemRegistro
{
    /// <summary>HKLM, visão de 64 bits.</summary>
    MaquinaPrograma64,

    /// <summary>HKLM\...\WOW6432Node (programas de 32 bits).</summary>
    MaquinaPrograma32,

    /// <summary>HKCU (instalado só para o usuário).</summary>
    Usuario,
}
