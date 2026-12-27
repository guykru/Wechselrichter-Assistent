using Avalonia.Controls;

namespace WrAssistent.App.Ansichten;

public partial class WartenAnsicht : UserControl
{
    public WartenAnsicht() => InitializeComponent();

    public WartenAnsicht(string titel, string hinweis)
        : this() => (Titel.Text, Hinweis.Text) = (titel, hinweis);
}
