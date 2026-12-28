using Avalonia.Controls;
using Avalonia.Threading;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Ansichten;

public partial class FirmwareAnsicht : UserControl
{
    public FirmwareAnsicht()
    {
        InitializeComponent();
        // Die Anfrage öffnet sich oben, der Knopf dazu kann weit unten stehen.
        Anfragekarte.PropertyChanged += (_, e) =>
        {
            if (e.Property == DataContextProperty && e.NewValue is Supportanfrage)
            {
                Dispatcher.UIThread.Post(Anfragekarte.BringIntoView, DispatcherPriority.Background);
            }
        };
    }
}
