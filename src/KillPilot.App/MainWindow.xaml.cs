using KillPilot.App.ViewModels;
using Microsoft.UI.Xaml;

namespace KillPilot.App;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
    }
}
