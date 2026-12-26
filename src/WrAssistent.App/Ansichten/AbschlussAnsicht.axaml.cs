using Avalonia.Controls;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Ansichten;

public partial class AbschlussAnsicht : UserControl
{
    public AbschlussAnsicht() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is AbschlussModell modell)
        {
            modell.Dialog ??= new Dateidialog(this);
        }
    }
}
