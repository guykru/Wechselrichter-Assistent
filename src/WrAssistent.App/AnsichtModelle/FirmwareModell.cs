using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Anlage in der Firmware-Übersicht.</summary>
public sealed record Firmwarezeile(Anlagenzeile Anlage, Firmwarestand? Stand, Firmwareurteil Urteil)
{
    public string Name => Anlage.Name;

    public string Kunde => Anlage.Kunde?.Name ?? "Noch ohne Kunde";

    public string Geraet => Anlage.Anlage.Geraetetyp.Trim() is { Length: > 0 } typ ? typ : Anlage.Geraet;

    public bool HatStand => Stand is not null;

    public string Main => $"MAIN {Stand?.Main ?? "–"}";

    public string Hmi => $"HMI {Stand?.Hmi ?? "–"}";

    public string Gelesen => $"gelesen am {Stand?.Zeit.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}";

    public string Text => Urteil.Text;

    public bool Warnt => Urteil.Lage == Firmwarelage.UpdatePruefen;

    public required IRelayCommand Oeffne { get; init; }

    public required IRelayCommand Frage { get; init; }

    public string OeffneName => $"{Name}, Geräteinfo öffnen";

    public string FrageName => $"Anfrage an Deye vorbereiten, {Name}";
}

/// <summary>Eine eingetragene Version, die Deye bestätigt hat.</summary>
public sealed record Freigabezeile(Firmwarefreigabe Freigabe, string Modell, IRelayCommand Aendere, IRelayCommand Loesche)
{
    public string Titel => Freigabe.Geraetetyp.Length > 0 ? $"{Modell}, {Freigabe.Geraetetyp}" : Modell;

    public string Version => Freigabe.Hmi.Length > 0 ? $"MAIN {Freigabe.Main}, HMI {Freigabe.Hmi}" : $"MAIN {Freigabe.Main}";

    public string Herkunft => $"{Freigabe.Quelle}, eingetragen am {Freigabe.Zeit.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}";

    public string AendereName => $"{Titel} ändern";

    public string LoescheName => $"{Titel} löschen";
}

/// <summary>
/// Welche Anlage welche Firmware hat, was Deye bestätigt hat, und die Anfrage an den Support. Die Seite sucht, lädt und
/// installiert nichts. Siehe docs/plan-firmware.md.
/// </summary>
public sealed partial class FirmwareModell : ObservableObject, IUngespeichert
{
    private readonly HauptModell _haupt;
    private Firmwarefreigabe? _geaendert;

    public FirmwareModell(HauptModell haupt)
    {
        _haupt = haupt;
        Modelle = haupt.Dienste.Modul.Modelle;
        Lies();
    }

    // Übersicht

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatZeilen), nameof(Zusammenfassung))]
    public partial IReadOnlyList<Firmwarezeile> Zeilen { get; private set; } = [];

    public bool HatZeilen => Zeilen.Count > 0;

    public string Zusammenfassung => string.Join(", ", new[]
    {
        Zaehle(Firmwarelage.UpdatePruefen, "Update prüfen"),
        Zaehle(Firmwarelage.StimmtUeberein, "stimmt überein"),
        Zaehle(Firmwarelage.OhneVergleich, "ohne Vergleich"),
        Zaehle(Firmwarelage.NichtGelesen, "nicht gelesen"),
    }.OfType<string>());

    private string? Zaehle(Firmwarelage lage, string name) =>
        Zeilen.Count(z => z.Urteil.Lage == lage) is > 0 and var n ? $"{n} {name}" : null;

    /// <summary>Wie viele Anlagen von der bestätigten Version abweichen, für den Knopf auf der Startseite.</summary>
    internal static int Abweichende(HauptModell haupt)
    {
        var staende = haupt.Dienste.Firmware.Staende();
        var freigaben = haupt.Dienste.Firmware.Freigaben();
        return haupt.Anlagen.Count(z => Firmwarevergleich.Beurteile(z.Anlage, staende.GetValueOrDefault(z.Anlage.Id),
            freigaben).Lage == Firmwarelage.UpdatePruefen);
    }

    private void Lies()
    {
        var firmware = _haupt.Dienste.Firmware;
        var staende = firmware.Staende();
        var freigaben = firmware.Freigaben();
        Zeilen =
        [
            .. _haupt.Anlagen.Select(z =>
                {
                    var stand = staende.GetValueOrDefault(z.Anlage.Id);
                    var gueltig = stand is not null && Firmwarevergleich.Gilt(z.Anlage, stand) ? stand : null;
                    return new Firmwarezeile(z, gueltig, Firmwarevergleich.Beurteile(z.Anlage, stand, freigaben))
                    {
                        Oeffne = new RelayCommand(() => _haupt.OeffneAnlage(z.Anlage.Id, ReiterId.Geraeteinfo)),
                        Frage = new RelayCommand(() => OeffneAnfrage(z.Anlage, gueltig)),
                    };
                })
                .OrderBy(z => z.Urteil.Lage).ThenBy(z => z.Anlage.Kunde is null)
                .ThenBy(z => z.Kunde, StringComparer.CurrentCulture).ThenBy(z => z.Name, StringComparer.CurrentCulture),
        ];
        Freigaben =
        [
            .. freigaben.Select(f => new Freigabezeile(f, Modellname(f.ModellId),
                new RelayCommand(() => Bearbeite(f)), new RelayCommand(() => FrageLoeschen(f)))),
        ];
    }

    private string Modellname(string id) => Modelle.FirstOrDefault(m => m.Id == id)?.Name ?? "Modell unbekannt";

    // Bestätigte Versionen

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFreigaben))]
    public partial IReadOnlyList<Freigabezeile> Freigaben { get; private set; } = [];

    public bool HatFreigaben => Freigaben.Count > 0;

    public IReadOnlyList<Modell> Modelle { get; }

    [ObservableProperty]
    public partial bool Bearbeitet { get; private set; }

    [ObservableProperty]
    public partial Modell? Modell { get; set; }

    [ObservableProperty]
    public partial string Geraetetyp { get; set; } = "";

    [ObservableProperty]
    public partial string Main { get; set; } = "";

    [ObservableProperty]
    public partial string Hmi { get; set; } = "";

    [ObservableProperty]
    public partial string Quelle { get; set; } = "";

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    public string? Ungespeichert =>
        Bearbeitet && (Modell, Geraetetyp, Main, Hmi, Quelle) != Felder(_geaendert)
            ? "Die bestätigte Version ist noch nicht gespeichert."
        : Anfrage is { IstGeaendert: true } ? "Dein Text an Deye wird nicht gespeichert. Kopiere ihn zuerst."
        : null;

    private (Modell?, string, string, string, string) Felder(Firmwarefreigabe? f) => f is null
        ? (null, "", "", "", "")
        : (Modelle.FirstOrDefault(m => m.Id == f.ModellId), f.Geraetetyp, f.Main, f.Hmi, f.Quelle);

    [RelayCommand]
    private void Eintragen() => Bearbeite(null);

    private void Bearbeite(Firmwarefreigabe? freigabe)
    {
        _geaendert = freigabe;
        (Modell, Geraetetyp, Main, Hmi, Quelle) = Felder(freigabe);
        Fehler = null;
        Bearbeitet = true;
    }

    [RelayCommand]
    private void Abbrechen() => Bearbeitet = false;

    [RelayCommand]
    private void Speichern()
    {
        var main = Firmwareversion.Ordne(Main, Firmwareversion.GruppenMain);
        var hmi = string.IsNullOrWhiteSpace(Hmi) ? "" : Firmwareversion.Ordne(Hmi, Firmwareversion.GruppenHmi);
        Fehler = Modell is null ? "Wähle das Modell."
            : main is null ? "Schreibe MAIN wie am Display: drei Gruppen mit je vier Zeichen, 0 bis 9 und A bis F."
            : hmi is null ? "Schreibe HMI wie am Display: zwei Gruppen mit je vier Zeichen, 0 bis 9 und A bis F. Oder lass das Feld leer."
            : string.IsNullOrWhiteSpace(Quelle) ? "Schreibe, woher die Angabe kommt."
            : null;
        if (Fehler is not null)
        {
            return;
        }

        try
        {
            _haupt.Dienste.Firmware.Speichere(new Firmwarefreigabe(Modell!.Id, Geraetetyp.Trim(), main!, hmi!, Quelle.Trim(),
                _haupt.Dienste.Jetzt), _geaendert);
            Bearbeitet = false;
            Lies();
        }
        catch (FreigabeVorhanden e)
        {
            Fehler = e.Message;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Nicht gespeichert: {e.Message}";
        }
    }

    private void FrageLoeschen(Firmwarefreigabe f) => _haupt.Frage("Bestätigte Version löschen?",
        "Die App vergleicht die betroffenen Anlagen dann nicht mehr. Ihre gelesene Firmware bleibt.", "Version löschen", () =>
        {
            try
            {
                _haupt.Dienste.Firmware.Loesche(f);
                Bearbeitet &= _geaendert != f;
                Lies();
            }
            catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
            {
                _haupt.Meldung = $"Nicht gelöscht: {e.Message}";
            }
        });

    // Anfrage

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatAnfrage))]
    public partial Supportanfrage? Anfrage { get; private set; }

    public bool HatAnfrage => Anfrage is not null;

    private void OeffneAnfrage(Anlage anlage, Firmwarestand? stand)
    {
        if (Anfrage is { IstGeaendert: true })
        {
            _haupt.Frage("Anderen Text beginnen?", "Dein geänderter Text an Deye geht dabei verloren.", "Neu beginnen",
                Oeffne, "Zurück zum Text");
            return;
        }

        Oeffne();

        void Oeffne() => Anfrage = new Supportanfrage(_haupt, anlage, stand, () => Anfrage = null);
    }

    [RelayCommand]
    private void AlleKunden() => _haupt.OeffneBereich(BereichId.Anlagen);
}
