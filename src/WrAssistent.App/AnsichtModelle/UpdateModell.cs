using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Update;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Der Bereich «Update». Ins Internet geht er nur, wenn jemand einen der beiden Knöpfe drückt.</summary>
public sealed partial class UpdateModell(HauptModell haupt, IUpdates updates) : ObservableObject, IDisposable
{
    private enum Stand { Ruhe, Sucht, Aktuell, Gefunden, Laedt, Startet }

    // Wer die Seite verlässt, bricht ab. Danach startet kein Update mehr.
    private readonly CancellationTokenSource _ende = new();
    private Updateangebot? _angebot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Titel), nameof(Text), nameof(KannSuchen), nameof(KannInstallieren), nameof(Laedt))]
    [NotifyCanExecuteChangedFor(nameof(InstalliereCommand))]
    private partial Stand Lage { get; set; }

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    /// <summary>Von 0 bis 1.</summary>
    [ObservableProperty]
    public partial double Fortschritt { get; private set; }

    public string Titel => Lage switch
    {
        Stand.Sucht => "Sucht nach einer neuen Version …",
        Stand.Aktuell => "Die App ist aktuell",
        Stand.Gefunden => $"Version {_angebot!.Version} ist da",
        Stand.Laedt => $"Version {_angebot!.Version} wird geladen …",
        Stand.Startet => "Das Update wird installiert …",
        _ => "Neue Version suchen",
    };

    public string Text => Lage switch
    {
        Stand.Gefunden when !updates.KannInstallieren =>
            $"Auf diesem Computer lässt sie sich nur von Hand installieren. Installiert ist Version {Anwendung.Version}.",
        Stand.Gefunden => $"Der Download ist {Megabyte} MB gross. Danach schliesst sich die App, wird ersetzt und öffnet sich wieder. "
            + "Kunden, Anlagen, Fotos und Einstellungen bleiben.",
        Stand.Laedt => "Bleib auf dieser Seite. Verlässt du sie, bricht der Download ab, und die bisherige Version bleibt.",
        Stand.Startet => "Die App schliesst sich und öffnet sich nach dem Update wieder.",
        _ => $"Installiert ist Version {Anwendung.Version}.",
    };

    public bool KannSuchen => Lage is Stand.Ruhe or Stand.Aktuell;

    /// <summary>Ob sich die App hier selbst ersetzen kann. Direkt aus dem DMG gestartet nennt sie nur die neue Version.</summary>
    public bool LaedtUpdate => updates.KannInstallieren;

    public string Uebertragung => "Die App fragt GitHub nur nach der neusten Version"
        + (LaedtUpdate ? " und lädt sie, wenn du es willst" : "")
        + ". Von selbst sucht sie nie. Kunden, Anlagen und Gerätewerte bleiben auf diesem Laptop.";

    public bool KannInstallieren => Lage == Stand.Gefunden && updates.KannInstallieren;

    public bool Laedt => Lage == Stand.Laedt;

    private string Megabyte => Math.Ceiling(_angebot!.Bytes / 1e6).ToString(CultureInfo.InvariantCulture);

    public void Dispose() => _ende.Cancel();

    [RelayCommand]
    private Task Suche() => Versuche(Stand.Sucht, Stand.Ruhe, async () =>
    {
        _angebot = await updates.Suche(_ende.Token);
        Lage = _angebot is null ? Stand.Aktuell : Stand.Gefunden;
    });

    [RelayCommand(CanExecute = nameof(KannInstallieren))]
    private Task Installiere() => Versuche(Stand.Laedt, Stand.Gefunden, async () =>
    {
        Fortschritt = 0;
        using var datei = await updates.Lade(_angebot!, new Progress<double>(f => Fortschritt = f), _ende.Token);
        _ende.Token.ThrowIfCancellationRequested();
        Lage = Stand.Startet;
        // Gleich schliesst sich die App. Ein halbes Backup soll es dabei nicht geben.
        await haupt.Backup.WarteAuf();
        _ende.Token.ThrowIfCancellationRequested();
        await updates.Starte(datei);
        haupt.Schliesse?.Invoke();
    });

    private async Task Versuche(Stand dabei, Stand beiFehler, Func<Task> arbeit)
    {
        Fehler = null;
        Lage = dabei;
        try
        {
            await arbeit();
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested)
        {
            // Die Seite ist zu.
        }
        catch (UpdateFehler e)
        {
            Fehler = e.Message;
            Lage = beiFehler;
        }
    }
}
