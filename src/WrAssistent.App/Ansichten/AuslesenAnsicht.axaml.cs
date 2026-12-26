using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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

    private async void SpeichereBericht(object? sender, RoutedEventArgs e)
    {
        if (_modell?.Testbericht is not { } text || TopLevel.GetTopLevel(this) is not { } fenster)
        {
            return;
        }

        try
        {
            var datei = await fenster.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Testbericht speichern",
                SuggestedFileName = _modell.TestberichtName,
                DefaultExtension = "txt",
                FileTypeChoices = [FilePickerFileTypes.TextPlain],
            });
            if (datei is null)
            {
                return;
            }

            await using var strom = await datei.OpenWriteAsync();
            await using var schreiber = new StreamWriter(strom);
            await schreiber.WriteAsync(text);
            Berichtstand.Text = $"Gespeichert als «{datei.Name}».";
        }
        catch (Exception fehler) when (fehler is IOException or UnauthorizedAccessException)
        {
            Berichtstand.Text = $"Nicht gespeichert: {fehler.Message}";
        }
    }
}
