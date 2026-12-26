using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Der Bereich «Datenschutz»: was die Kundendaten schützt und wo es unverschlüsselte Kopien gibt.</summary>
public sealed partial class DatenschutzModell : ObservableObject, IDisposable
{
    // Führt direkt zur Seite «Geräteverschlüsselung». Kennt Windows sie nicht, öffnet es die Einstellungen.
    private static readonly Uri Einstellungsseite = new("ms-settings:deviceencryption");

    private readonly HauptModell _haupt;
    private readonly Altkopien _altkopien;

    public DatenschutzModell(HauptModell haupt)
    {
        _haupt = haupt;
        _altkopien = new Altkopien(haupt.Dienste.Datenordner);
        LiesKopien();
        Schutz.PropertyChanged += BeiAenderung;
        // Vielleicht kommt der Installateur gerade aus den Windows-Einstellungen zurück.
        _ = Schutz.Pruefe();
    }

    public Schutzstand Schutz => _haupt.Schutz;

    private Plattenschutz Stand => Schutz.Stand;

    public bool IstGut => Stand == Plattenschutz.Geschuetzt;

    public bool IstSchlecht => Schutz.Mahnt;

    public bool IstUnklar => !IstGut && !IstSchlecht;

    public bool ZeigtEinstellungen => Schutz.Geprueft && !IstGut;

    public string Titel => !Schutz.Geprueft ? "Zustand der Festplatte wird geprüft …" : Stand switch
    {
        Plattenschutz.Geschuetzt => "Kundendaten sind geschützt",
        Plattenschutz.NichtVerschluesselt => "Die Festplatte ist nicht verschlüsselt",
        Plattenschutz.Ausgesetzt => "Der Schutz der Festplatte ist nicht aktiv",
        Plattenschutz.WirdVerschluesselt => "Windows verschlüsselt die Festplatte gerade",
        _ => "Unklar, ob die Festplatte verschlüsselt ist",
    };

    public string Text => !Schutz.Geprueft ? "" : Stand switch
    {
        Plattenschutz.Geschuetzt => "Geht der Laptop verloren, kann ohne deine Windows-Anmeldung oder den "
            + "Wiederherstellungsschlüssel niemand die Daten lesen.",
        Plattenschutz.NichtVerschluesselt => "Wer den Laptop findet, könnte Namen, Adressen und Fotos deiner Kunden lesen. "
            + "Schalte in Windows die Geräteverschlüsselung ein und bewahre den Wiederherstellungsschlüssel auf.",
        Plattenschutz.Ausgesetzt => "Die Daten sind verschlüsselt, aber der Schlüssel liegt offen auf dem Laptop. Schalte den "
            + "Schutz in den Windows-Einstellungen fertig ein und bewahre den Wiederherstellungsschlüssel auf.",
        Plattenschutz.WirdVerschluesselt => "Das kann einige Stunden dauern. Danach sind die Kundendaten geschützt. "
            + "Bewahre den Wiederherstellungsschlüssel auf.",
        _ => "Windows gibt der App dazu keine Auskunft. Sieh in den Windows-Einstellungen unter "
            + "«Geräteverschlüsselung» oder «BitLocker» nach, ob der Schutz eingeschaltet ist.",
    };

    public string Festplatte => !Schutz.Geprueft ? "Wird geprüft …" : Stand switch
    {
        Plattenschutz.Geschuetzt => "Verschlüsselt",
        Plattenschutz.NichtVerschluesselt => "Nicht verschlüsselt",
        Plattenschutz.Ausgesetzt => "Schutz nicht aktiv",
        Plattenschutz.WirdVerschluesselt => "Wird verschlüsselt",
        _ => "Unbekannt",
    };

    // Ohne Passwort und Ordner gibt es kein Backup, also auch nichts Verschlüsseltes.
    public string BackupStand => _haupt.Backup.IstEingerichtet || _haupt.Backup.Stand.Zeit is not null
        ? "Verschlüsselt" : "Noch nicht eingerichtet";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatKopien), nameof(KopienStand), nameof(KopienText))]
    public partial IReadOnlyList<Altkopie> Kopien { get; private set; } = [];

    public bool HatKopien => Kopien.Count > 0;

    public string KopienStand => Kopien.Count switch
    {
        0 => "Keine",
        1 => "1 Kopie",
        var n => $"{n} Kopien",
    };

    public string KopienText => HatKopien
        ? "Vor einer neuen Version und vor jedem Wiederherstellen legt die App eine Kopie an, ohne Passwort. Vorhanden: "
            + string.Join(", ", Kopien.Select(k => k.Zeit.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)).Distinct())
            + "."
        : "Vor einer neuen Version und vor jedem Wiederherstellen legt die App eine Kopie an, ohne Passwort.";

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    public void Dispose() => Schutz.PropertyChanged -= BeiAenderung;

    [RelayCommand]
    private async Task EinstellungenOeffnen()
    {
        Fehler = null;
        try
        {
            if (_haupt.Dialoge is { } dialoge && !await dialoge.OeffneAdresse(Einstellungsseite))
            {
                Fehler = EinstellungenVonHand;
            }
        }
        // Was Windows beim Öffnen tut, soll die App nicht beenden.
        catch (Exception)
        {
            Fehler = EinstellungenVonHand;
        }
    }

    private const string EinstellungenVonHand =
        "Die Einstellungen lassen sich hier nicht öffnen. Öffne sie über das Startmenü und suche nach «Geräteverschlüsselung».";

    [RelayCommand]
    private Task Erneut() => Schutz.Pruefe();

    [RelayCommand]
    private void KopienLoeschen() => _haupt.Frage("Alte Kopien löschen?",
        "Danach lässt sich ein früherer Stand nur noch aus einem Backup zurückholen. Deine heutigen Daten bleiben.",
        "Kopien löschen", () =>
        {
            Fehler = null;
            try
            {
                _altkopien.LoescheAlle();
            }
            catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
            {
                Fehler = $"Nicht alle Kopien sind gelöscht: {e.Message}";
            }

            LiesKopien();
        });

    private void LiesKopien() => Kopien = _altkopien.Alle();

    private void BeiAenderung(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(string.Empty);
}
