using System.Collections.ObjectModel;
using System.Security.Principal;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KillPilot.Core.Poc;
using KillPilot.Core.Programas;

namespace KillPilot.App.ViewModels;

/// <summary>ViewModel da tela da prova de conceito (marco 1). Será substituída no marco 2.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public ObservableCollection<ProgramaInstalado> Programas { get; } = [];

    public ObservableCollection<PassoPoc> Passos { get; } = [];

    [ObservableProperty]
    public partial string Resumo { get; set; } = "Clique em um botão.";

    public string EstadoAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent())
        .IsInRole(WindowsBuiltInRole.Administrator)
        ? "Rodando como administrador"
        : "ATENÇÃO: NÃO está como administrador";

    [RelayCommand]
    private void ListarProgramas()
    {
        var lista = new LeitorProgramas().Listar();
        Programas.Clear();
        foreach (var programa in lista.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase))
        {
            Programas.Add(programa);
        }

        Resumo = $"{lista.Count} programas visíveis " +
                 $"(HKLM 64: {lista.Count(p => p.Origem == OrigemRegistro.MaquinaPrograma64)}, " +
                 $"HKLM 32: {lista.Count(p => p.Origem == OrigemRegistro.MaquinaPrograma32)}, " +
                 $"HKCU: {lista.Count(p => p.Origem == OrigemRegistro.Usuario)}).";
    }

    [RelayCommand]
    private void CriarChave() => Mostrar(TesteEscritaRegistro.Criar(), "Criar");

    [RelayCommand]
    private void Verificar() => Mostrar(TesteEscritaRegistro.Verificar(esperaExistir: true), "Verificar (esperando que a chave exista)");

    [RelayCommand]
    private void ApagarChave() => Mostrar(TesteEscritaRegistro.Apagar(), "Apagar");

    private void Mostrar(IReadOnlyList<PassoPoc> passos, string acao)
    {
        Passos.Clear();
        foreach (var passo in passos)
        {
            Passos.Add(passo with { Descricao = $"{(passo.Passou ? "OK  " : "FALHOU  ")}{passo.Descricao}" });
        }

        var falhas = passos.Count(p => !p.Passou);
        Resumo = falhas == 0
            ? $"{acao}: todos os {passos.Count} passos passaram."
            : $"{acao}: {falhas} de {passos.Count} passos FALHARAM. Não siga em frente.";
    }
}
