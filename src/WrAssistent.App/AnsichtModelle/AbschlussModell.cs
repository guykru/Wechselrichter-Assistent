using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Punkt, der vor der Übergabe noch fehlt. «Öffnen» führt zum Schritt.</summary>
public sealed record OffenerPunkt(string Titel, string Text, IRelayCommand Oeffne)
{
    public string OeffnenName => $"{Titel} öffnen";
}

/// <summary>Eine Zeile der Vorschau.</summary>
public sealed record Protokollzeile(string Titel, string Werte, string Foto, string Stand, bool Erledigt);

/// <summary>Der Abschluss: was noch offen ist, eine Bemerkung und das Protokoll als PDF.</summary>
public sealed partial class AbschlussModell : ObservableObject, IUngespeichert
{
    private readonly HauptModell _haupt;
    private readonly Guid _anlageId;
    private readonly bool _bereit;

    private string? _gespeichertUnter;

    public AbschlussModell(HauptModell haupt, AnlageModell anlage)
    {
        _haupt = haupt;
        _anlageId = anlage.Id;
        var daten = Protokollablage.Stelle(haupt.Dienste, anlage.Id);
        var betroffen = new Nachpruefung(haupt.Dienste.Einstellungen)
            .Betroffen(anlage.Id, [.. daten.Schritte.Select(s => s.Schritt)], daten.Soll,
                daten.Schritte.ToDictionary(s => s.Schritt.Id, s => s.Stand))
            .Select(s => s.Id).ToHashSet();

        OffenePunkte = [.. daten.Schritte
            .Select(s => (s.Schritt, Text: WasFehlt(s, betroffen.Contains(s.Schritt.Id), AnzahlFotos(daten, s.Schritt))))
            .Where(p => p.Text.Length > 0)
            .Select(p => new OffenerPunkt(p.Schritt.Titel, p.Text, new RelayCommand(() => OeffneSchritt(p.Schritt.Id))))];
        Zeilen = [.. daten.Schritte.Select(s => Zeile(daten, s, betroffen.Contains(s.Schritt.Id)))];
        Kennzeile = $"{anlage.Name}, {anlage.Beschreibung}";
        Datum = daten.Erstellt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        Regeln = $"Regelversion {daten.Soll.Regelversion}";
        Bemerkung = daten.Bemerkung;
        _bereit = true;
    }

    public IReadOnlyList<OffenerPunkt> OffenePunkte { get; }

    public bool HatOffenes => OffenePunkte.Count > 0;

    public string Titel => OffenePunkte.Count switch
    {
        0 => "Bereit zum Speichern",
        1 => "Noch 1 Punkt offen",
        var n => $"Noch {n} Punkte offen",
    };

    public string Text => HatOffenes
        ? "Du kannst das Protokoll trotzdem speichern. Offene Punkte sind darin gekennzeichnet."
        : "Alle Schritte sind eingestellt und die nötigen Fotos sind da.";

    public IReadOnlyList<Protokollzeile> Zeilen { get; }

    public string Kennzeile { get; }

    public string Datum { get; }

    public string Regeln { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatBemerkung))]
    public partial string Bemerkung { get; set; }

    public bool HatBemerkung => !string.IsNullOrWhiteSpace(Bemerkung);

    [ObservableProperty]
    public partial string? Bemerkungsfehler { get; private set; }

    /// <summary>Setzt die Ansicht.</summary>
    public IDateidialog? Dialog { get; set; }

    [ObservableProperty]
    public partial string? PdfFehler { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PdfOrt))]
    public partial bool PdfGespeichert { get; private set; }

    public string PdfOrt => _gespeichertUnter ?? "";

    public string? Ungespeichert => Bemerkungsfehler is null ? null : "Die Bemerkung liess sich nicht speichern.";

    private static int AnzahlFotos(ProtokollDaten daten, Schritt schritt) =>
        daten.Fotos.Count(f => f.SchrittId == schritt.Id);

    private static string WasFehlt(SchrittMitStand s, bool nachpruefen, int fotos)
    {
        var stand = nachpruefen ? "Sollwerte haben sich geändert, nochmals prüfen"
            : s.Stand == Schrittstand.Spaeter ? "Auf später verschoben"
            : s.Stand == Schrittstand.Offen ? "Noch nicht eingestellt"
            : "";
        var foto = s.Schritt.Sicherheitsrelevant && fotos == 0 ? "Foto fehlt" : "";
        return string.Join(", ", new[] { stand, foto }.Where(t => t.Length > 0));
    }

    private static Protokollzeile Zeile(ProtokollDaten daten, SchrittMitStand s, bool nachpruefen)
    {
        var fotos = AnzahlFotos(daten, s.Schritt);
        var foto = fotos > 0 ? fotos.ToString(CultureInfo.InvariantCulture)
            : s.Schritt.Sicherheitsrelevant ? "fehlt" : "";
        return s.Stand == Schrittstand.Erledigt
            ? new Protokollzeile(s.Schritt.Titel, Werte(daten, s.Schritt), foto,
                nachpruefen ? "prüfen" : "erledigt", !nachpruefen)
            : new Protokollzeile(s.Schritt.Titel, "noch nicht eingestellt", foto,
                s.Stand == Schrittstand.Spaeter ? "später" : "offen", false);
    }

    // «Low Batt: 15 % statt 10 %»
    private static string Werte(ProtokollDaten daten, Schritt schritt)
    {
        var teile = new List<string>();
        foreach (var feld in schritt.Felder)
        {
            if (daten.Ist.FirstOrDefault(i => i.SollwertId == feld.SollwertId) is not { } ist)
            {
                continue;
            }

            var soll = daten.Soll.Werte.FirstOrDefault(w => w.Id == feld.SollwertId);
            var statt = soll is { Wert: { } wert, Status: RegelStatus.Bestaetigt } && !Werteingabe.Gleich(wert, ist.Wert)
                ? $" statt {Anzeige.Feldwert(feld.Name, wert, soll.Einheit)}"
                : "";
            teile.Add($"{feld.Name}: {Anzeige.Feldwert(feld.Name, ist.Wert, soll?.Einheit)}{statt}");
        }

        return string.Join(", ", teile);
    }

    private void OeffneSchritt(string schrittId)
    {
        _haupt.OeffneReiter(ReiterId.Einrichtung);
        (_haupt.Inhalt as EinrichtungModell)?.Oeffne(schrittId);
    }

    partial void OnBemerkungChanged(string value)
    {
        if (!_bereit)
        {
            return;
        }

        try
        {
            _haupt.Dienste.Anlagen.SetzeBemerkung(_anlageId, value);
            Bemerkungsfehler = null;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Bemerkungsfehler = $"Nicht gespeichert: {e.Message}";
        }
    }

    [RelayCommand]
    private async Task SpeicherePdf()
    {
        PdfFehler = null;
        PdfGespeichert = false;
        try
        {
            // Die Bemerkung von hier, falls sie sich nicht in die Datenbank schreiben liess.
            var daten = Protokollablage.Stelle(_haupt.Dienste, _anlageId) with { Bemerkung = Bemerkung };
            if (Dialog is null || await Dialog.WaehlePdfZiel(ProtokollErsteller.Dateiname(daten)) is not { } ziel)
            {
                return;
            }

            await Task.Run(() => Protokollablage.Schreibe(daten, ziel));
            _gespeichertUnter = ziel;
            PdfGespeichert = true;
        }
        // Am häufigsten ist das alte PDF noch offen. Jeder andere Fehler soll die App auch nicht beenden.
        catch (Exception e)
        {
            PdfFehler = "Das PDF ist nicht gespeichert. Ist ein PDF mit diesem Namen noch geöffnet, schliesse es "
                + $"zuerst. Sonst wähle einen anderen Ordner. ({e.Message})";
        }
    }

    [RelayCommand]
    private async Task OeffnePdf()
    {
        if (_gespeichertUnter is not { } pfad || Dialog is null)
        {
            return;
        }

        try
        {
            PdfFehler = File.Exists(pfad) && await Dialog.Oeffne(pfad) ? null
                : $"Das PDF lässt sich hier nicht öffnen. Es liegt unter {pfad}.";
        }
        // Was ein fremdes Programm beim Start tut, soll die App nicht beenden.
        catch (Exception e)
        {
            PdfFehler = $"Das PDF lässt sich hier nicht öffnen: {e.Message}";
        }
    }
}
