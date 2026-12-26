using Avalonia;
using Avalonia.Controls;

namespace WrAssistent.App.Ansichten;

/// <summary>Fotos auswählen, ansehen und löschen. Das Modell ist eine Fotoliste.</summary>
public partial class Fotofeld : UserControl
{
    public static readonly StyledProperty<bool> KannZiehenProperty =
        AvaloniaProperty.Register<Fotofeld, bool>(nameof(KannZiehen));

    public Fotofeld() => InitializeComponent();

    /// <summary>Die Seite nimmt auch hineingezogene Dateien an.</summary>
    public bool KannZiehen
    {
        get => GetValue(KannZiehenProperty);
        set => SetValue(KannZiehenProperty, value);
    }
}
