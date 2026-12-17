using KillPilot.App.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace KillPilot.App;

public sealed partial class MainWindow : Window
{
    /// <summary>Abaixo desta largura o menu vira compacto (48 px).</summary>
    private const double LarguraParaMenuAberto = 1200;

    private bool? _menuAbertoAntes;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(BarraTitulo);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        // Sem pacote MSIX, "ms-appx://" não resolve: carrega pelo caminho do arquivo.
        var icone16 = Path.Combine(AppContext.BaseDirectory, "Assets", "killpilot-16.png");
        if (File.Exists(icone16))
        {
            IconeTitulo.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(icone16));
        }

        var iconePath = Path.Combine(AppContext.BaseDirectory, "Assets", "killpilot.ico");
        if (File.Exists(iconePath))
        {
            AppWindow.SetIcon(iconePath);
        }

        // Janela de referência 1280x800; mínima 1024x700.
        AppWindow.Resize(new SizeInt32(1280, 800));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 1024;
            presenter.PreferredMinimumHeight = 700;
        }

        SizeChanged += AoMudarTamanho;
        Navegacao.SelectedItem = ItemProgramas;
    }

    private void AoMudarTamanho(object sender, WindowSizeChangedEventArgs e)
    {
        var aberto = e.Size.Width >= LarguraParaMenuAberto;
        if (aberto != _menuAbertoAntes)
        {
            _menuAbertoAntes = aberto;
            Navegacao.IsPaneOpen = aberto;
        }
    }

    private void AoInvocarItem(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        // Clicar no item já selecionado não dispara SelectionChanged: volta à tela raiz da seção.
        var pagina = PaginaDaTag(args.InvokedItemContainer?.Tag as string);
        if (pagina is not null && Quadro.CurrentSourcePageType != pagina)
        {
            Quadro.Navigate(pagina);
        }
    }

    private static Type? PaginaDaTag(string? tag) => tag switch
    {
        "programas" => typeof(ProgramasPage),
        "historico" => typeof(HistoricoPage),
        "configuracoes" => typeof(ConfiguracoesPage),
        _ => null,
    };

    private void AoMudarSelecao(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var pagina = PaginaDaTag(args.SelectedItemContainer?.Tag as string);

        if (pagina is not null && Quadro.CurrentSourcePageType != pagina)
        {
            Quadro.Navigate(pagina);
        }
    }
}
