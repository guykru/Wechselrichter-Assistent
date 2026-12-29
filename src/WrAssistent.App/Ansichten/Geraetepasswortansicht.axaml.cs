using Avalonia;
using Avalonia.Controls;

namespace WrAssistent.App.Ansichten;

/// <summary>Das Gerätepasswort: zuerst ein Knopf, offen der Wert oder das Feld zum Eintippen.</summary>
public partial class Geraetepasswortansicht : UserControl
{
    public static readonly StyledProperty<bool> MitLoeschenProperty =
        AvaloniaProperty.Register<Geraetepasswortansicht, bool>(nameof(MitLoeschen));

    public Geraetepasswortansicht() => InitializeComponent();

    /// <summary>Löschen geht nur unter «Einstellungen», nicht mitten in der Einrichtung.</summary>
    public bool MitLoeschen
    {
        get => GetValue(MitLoeschenProperty);
        set => SetValue(MitLoeschenProperty, value);
    }
}
