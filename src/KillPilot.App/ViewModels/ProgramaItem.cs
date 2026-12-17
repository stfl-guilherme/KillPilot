using CommunityToolkit.Mvvm.ComponentModel;
using KillPilot.Core.Programas;

namespace KillPilot.App.ViewModels;

/// <summary>Uma linha da lista: o programa lido do registro mais o estado do tamanho.</summary>
public sealed partial class ProgramaItem : ObservableObject
{
    public ProgramaItem(ProgramaInstalado programa)
    {
        Programa = programa;
        TamanhoBytes = programa.TamanhoEstimadoBytes;
        DataInstalacao = Core.Programas.DataInstalacao.Interpretar(programa.DataInstalacao);
    }

    public ProgramaInstalado Programa { get; }

    public DateOnly? DataInstalacao { get; }

    [ObservableProperty]
    public partial long? TamanhoBytes { get; set; }

    [ObservableProperty]
    public partial bool CalculandoTamanho { get; set; }

    public string Nome => Programa.Nome;

    public string Editor => Programa.Editor ?? "—";

    public string Versao => Programa.Versao ?? "—";

    public string Inicial => Programa.Nome.Length > 0 ? char.ToUpperInvariant(Programa.Nome[0]).ToString() : "?";

    public string TamanhoTexto => CalculandoTamanho ? "Calculando…" : FormatadorTamanho.Formatar(TamanhoBytes);

    public string DataTexto => Core.Programas.DataInstalacao.Formatar(DataInstalacao);

    public bool SoParaEsteUsuario => Programa.Origem == OrigemRegistro.Usuario;

    public string LocalTexto => string.IsNullOrWhiteSpace(Programa.LocalInstalacao) ? "—" : Programa.LocalInstalacao.Trim().Trim('"');

    public bool TemLocal => Directory.Exists(LocalTexto);

    /// <summary>Usado pelo leitor de tela como nome da linha na lista.</summary>
    public override string ToString() => $"{Nome}, {Editor}, {TamanhoTexto}";

    partial void OnTamanhoBytesChanged(long? value) => OnPropertyChanged(nameof(TamanhoTexto));

    partial void OnCalculandoTamanhoChanged(bool value) => OnPropertyChanged(nameof(TamanhoTexto));
}
