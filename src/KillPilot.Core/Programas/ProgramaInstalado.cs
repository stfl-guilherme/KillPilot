namespace KillPilot.Core.Programas;

/// <summary>Uma entrada da lista de programas, já interpretada.</summary>
public sealed record ProgramaInstalado(
    string NomeChave,
    string Nome,
    string? Editor,
    string? Versao,
    string? DataInstalacao,
    long? TamanhoEstimadoBytes,
    string? LocalInstalacao,
    string? ComandoDesinstalar,
    string? ComandoDesinstalarSilencioso,
    string? IconeExibicao,
    OrigemRegistro Origem,
    string CaminhoChave);
