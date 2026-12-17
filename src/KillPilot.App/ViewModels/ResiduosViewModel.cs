using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using KillPilot.Core.Programas;
using KillPilot.Core.Residuos;

namespace KillPilot.App.ViewModels;

/// <summary>Prévia dos resíduos de um programa. Somente leitura: nada aqui remove nada.</summary>
public sealed partial class ResiduosViewModel : ObservableObject
{
    private CancellationTokenSource? _cancelamento;

    public ObservableCollection<ResiduoItem> Arquivos { get; } = [];

    public ObservableCollection<ResiduoItem> Registro { get; } = [];

    [ObservableProperty]
    public partial string Titulo { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Resumo { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool Carregando { get; set; }

    [ObservableProperty]
    public partial bool Vazio { get; set; }

    [ObservableProperty]
    public partial string TituloArquivos { get; set; } = "Arquivos e pastas";

    [ObservableProperty]
    public partial string TituloRegistro { get; set; } = "Registro";

    public async Task CarregarAsync(ProgramaInstalado programa, IReadOnlyList<ProgramaInstalado> todos)
    {
        Cancelar();
        var cancelamento = new CancellationTokenSource();
        _cancelamento = cancelamento;

        Titulo = $"Resíduos de {programa.Nome}";
        Carregando = true;
        try
        {
            var lista = await Task.Run(() => VarreduraResiduos.Padrao().Executar(programa, todos, cancelamento.Token), cancelamento.Token);

            Arquivos.Clear();
            Registro.Clear();
            foreach (var r in lista)
            {
                (r.Tipo == TipoResiduo.Pasta ? Arquivos : Registro).Add(new ResiduoItem(r));
            }

            TituloArquivos = $"Arquivos e pastas ({Arquivos.Count})";
            TituloRegistro = $"Registro ({Registro.Count})";
            Vazio = lista.Count == 0;

            var total = lista.Where(r => r.Tipo == TipoResiduo.Pasta).Sum(r => r.TamanhoBytes ?? 0);
            Resumo = lista.Count == 0
                ? string.Empty
                : $"{lista.Count} itens: {lista.Count(r => r.Selo == SeloResiduo.Seguro)} seguros, "
                  + $"{lista.Count(r => r.Selo == SeloResiduo.Provavel)} prováveis, "
                  + $"{lista.Count(r => r.Selo == SeloResiduo.Verificar)} para verificar · {FormatadorTamanho.Formatar(total)} em arquivos";
        }
        catch (OperationCanceledException)
        {
            // Saiu da tela antes de terminar.
        }
        finally
        {
            Carregando = false;
        }
    }

    public void Cancelar()
    {
        _cancelamento?.Cancel();
        _cancelamento = null;
    }
}
