using Avalonia.Controls;
using Avalonia.Threading;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.DeyeLesen;

namespace WrAssistent.App.Ansichten;

public partial class AuslesenAnsicht : UserControl
{
    private AuslesenModell? _modell;

    public AuslesenAnsicht() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_modell is not null)
        {
            _modell.FeldGewuenscht -= ZeigeFeld;
        }

        _modell = DataContext as AuslesenModell;
        if (_modell is not null)
        {
            _modell.FeldGewuenscht += ZeigeFeld;
        }
    }

    // Erst nach dem Aufklappen des Formulars lässt sich ein Feld darin fokussieren.
    private void ZeigeFeld(Angabe angabe) => Dispatcher.UIThread.Post(() =>
    {
        Control feld = angabe switch
        {
            Angabe.IpAdresse => IpAdresse,
            Angabe.LoggerSeriennummer => LoggerSeriennummer,
            Angabe.LoggerFirmware => LoggerFirmware,
            Angabe.ModbusAdresse => ModbusAdresse,
            Angabe.Verbindungsart => Verbindungsart,
            _ => Modell,
        };
        feld.BringIntoView();
        feld.Focus();
    }, DispatcherPriority.Background);
}
