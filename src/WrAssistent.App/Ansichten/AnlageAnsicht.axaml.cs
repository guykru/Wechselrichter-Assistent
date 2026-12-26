using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace WrAssistent.App.Ansichten;

public partial class AnlageAnsicht : UserControl
{
    public AnlageAnsicht()
    {
        InitializeComponent();
        Modelle.KeyDown += (_, e) => Wandere(Modelle, 3, e);
        Batterien.KeyDown += (_, e) => Wandere(Batterien, 1, e);
    }

    // Tab hält bei einer Gruppe nur einmal an. Darin führen die Pfeile weiter, die Leertaste wählt.
    private static void Wandere(ItemsControl gruppe, int spalten, KeyEventArgs e)
    {
        var schritt = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -spalten,
            Key.Down => spalten,
            _ => 0,
        };
        var knoepfe = gruppe.GetVisualDescendants().OfType<RadioButton>().ToList();
        var jetzt = knoepfe.FindIndex(k => k.IsFocused);
        if (schritt == 0 || jetzt < 0)
        {
            return;
        }

        e.Handled = true;
        if (jetzt + schritt >= 0 && jetzt + schritt < knoepfe.Count)
        {
            knoepfe[jetzt + schritt].Focus(NavigationMethod.Directional);
        }
    }
}
