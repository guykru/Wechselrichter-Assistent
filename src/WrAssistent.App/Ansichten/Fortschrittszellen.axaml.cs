using Avalonia;
using Avalonia.Controls;

namespace WrAssistent.App.Ansichten;

/// <summary>Eine Zelle je Schritt. Der DataContext ist ein Fortschritt.</summary>
public partial class Fortschrittszellen : UserControl
{
    public static readonly StyledProperty<bool> AufNachtProperty =
        AvaloniaProperty.Register<Fortschrittszellen, bool>(nameof(AufNacht));

    public static readonly StyledProperty<double> AbstandProperty =
        AvaloniaProperty.Register<Fortschrittszellen, double>(nameof(Abstand), 3);

    public Fortschrittszellen() => InitializeComponent();

    /// <summary>Farben für dunklen Grund.</summary>
    public bool AufNacht
    {
        get => GetValue(AufNachtProperty);
        set => SetValue(AufNachtProperty, value);
    }

    public double Abstand
    {
        get => GetValue(AbstandProperty);
        set => SetValue(AbstandProperty, value);
    }
}
