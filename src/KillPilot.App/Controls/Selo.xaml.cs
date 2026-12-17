using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace KillPilot.App.Controls;

/// <summary>Selo (ícone + texto). A cor vem do estilo aplicado (KpSelo*Style), nunca fixa.</summary>
public sealed partial class Selo : UserControl
{
    public static readonly DependencyProperty TextoProperty =
        DependencyProperty.Register(nameof(Texto), typeof(string), typeof(Selo), new PropertyMetadata(string.Empty, AoMudarTexto));

    public static readonly DependencyProperty GlifoProperty =
        DependencyProperty.Register(nameof(Glifo), typeof(string), typeof(Selo), new PropertyMetadata("\uE73E"));

    public Selo()
    {
        InitializeComponent();
    }

    public string Texto
    {
        get => (string)GetValue(TextoProperty);
        set => SetValue(TextoProperty, value);
    }

    /// <summary>Glifo da fonte Segoe Fluent Icons (por padrão, o "check").</summary>
    public string Glifo
    {
        get => (string)GetValue(GlifoProperty);
        set => SetValue(GlifoProperty, value);
    }

    private static void AoMudarTexto(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        AutomationProperties.SetName((Selo)d, (string)e.NewValue);
}
