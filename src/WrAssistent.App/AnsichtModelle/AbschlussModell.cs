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
        var daten = Protokollablage.Einrichtung(haupt.Dienste, anlage.Id);
        // Eine verlorene Datei zählt nicht als Foto, das PDF kann sie auch nicht zeigen.
        var pfade = daten.FotoDateien.ToDictionary(d => d.FotoId, d => d.Pfad);
        var fotos = daten.Fotos.ToLookup(f => f.SchrittId,
            f => ProtokollErsteller.Fotofehler(f, pfade.GetValueOrDefault(f.Id)) is null);

        OffenePunkte =
        [
            .. daten.Schritte.SelectMany(s => OhneSollwert(daten, s.Schritt).Prepend(WasFehlt(s, fotos[s.Schritt.Id]))
                .Where(text => text.Length > 0)
                .Select(text => new OffenerPunkt(s.Schritt.Titel, text,
                    new RelayCommand(() => OeffneSchritt(s.Schritt.Id))))),
            .. new[] { Typenschild.Wechselrichter, Typenschild.Batterie }.Where(id => fotos[id].Contains(false))
                .Select(id => new OffenerPunkt(Typenschild.Name(id)!, "Foto nicht darstellbar",
                    new RelayCommand(() => haupt.OeffneReiter(ReiterId.Anlage)))),
        ];
        Zeilen = [.. daten.Schritte.Select(s => Zeile(daten, s, fotos[s.Schritt.Id].Count(da => da)))];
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

    [ObservableProperty]
    public partial string? PdfFehler { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PdfOrt))]
    public partial bool PdfGespeichert { get; private set; }

    public string PdfOrt => _gespeichertUnter ?? "";

    public string? Ungespeichert => Bemerkungsfehler is null ? null : "Die Bemerkung liess sich nicht speichern.";

    private static string WasFehlt(SchrittMitStand s, IEnumerable<bool> fotos)
    {
        var stand = s.Nachpruefen ? "Sollwerte haben sich geändert, nochmals prüfen"
            : s.Stand == Schrittstand.Spaeter ? "Auf später verschoben"
            : s.Stand == Schrittstand.Offen ? "Noch nicht eingestellt"
            : "";
        var foto = s.Schritt.Sicherheitsrelevant && !fotos.Contains(true) ? "Foto fehlt"
            : fotos.Contains(false) ? "Foto nicht darstellbar"
            : "";
        return string.Join(", ", new[] { stand, foto }.Where(t => t.Length > 0));
    }

    // Eingestellt ist dort etwas, aber keine Quelle bestätigt es. Das PDF nennt es ebenso.
    private static IEnumerable<string> OhneSollwert(ProtokollDaten daten, Schritt schritt)
    {
        foreach (var feld in schritt.Felder)
        {
            if (daten.Soll.Werte.FirstOrDefault(w => w.Id == feld.SollwertId) is { } soll
                && (soll.Wert is null || soll.Status == RegelStatus.Offen)
                && daten.Ist.FirstOrDefault(i => i.SollwertId == feld.SollwertId) is { } ist)
            {
                yield return (soll.Wert is null ? "Kein Sollwert für " : "Sollwert unbestätigt: ") + feld.Name
                    + (ist.Herkunft == Herkunft.Ausgelesen ? ", ausgelesen "
                        : daten.Vorgesehen.Contains(feld.SollwertId) ? ", vorgesehen " : ", von Hand ")
                    + Anzeige.Feldwert(feld.Name, ist.Wert, soll.Einheit);
            }
        }
    }

    private static Protokollzeile Zeile(ProtokollDaten daten, SchrittMitStand s, int fotos)
    {
        var foto = fotos > 0 ? fotos.ToString(CultureInfo.InvariantCulture)
            : s.Schritt.Sicherheitsrelevant ? "fehlt" : "";
        return s.Stand == Schrittstand.Erledigt
            ? new Protokollzeile(s.Schritt.Titel, Werte(daten, s.Schritt), foto,
                s.Nachpruefen ? "nochmals prüfen" : "erledigt", !s.Nachpruefen)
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

        // Das gespeicherte PDF enthält noch die alte.
        PdfGespeichert = false;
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

    /// <summary>Ohne festen Ordner fragt der grosse Knopf ohnehin nach dem Ort.</summary>
    public bool HatFestenOrdner => _haupt.PdfOrdner is not null;

    [RelayCommand]
    private async Task SpeicherePdf(string? wohin)
    {
        PdfFehler = null;
        PdfGespeichert = false;
        try
        {
            // Die Bemerkung von hier, falls sie sich nicht in die Datenbank schreiben liess.
            var daten = Protokollablage.Einrichtung(_haupt.Dienste, _anlageId) with { Bemerkung = Bemerkung };
            if (await Pdfziel.Bestimme(_haupt, "Protokoll speichern", daten, wohin == Pdfziel.Woanders) is not { } ziel)
            {
                return;
            }

            var verlaufsfehler = await Task.Run(() => Protokollablage.Speichere(_haupt.Dienste, daten, ziel));
            _gespeichertUnter = ziel;
            PdfGespeichert = daten.Bemerkung == Bemerkung;
            PdfFehler = PdfGespeichert ? verlaufsfehler
                : "Die Bemerkung hat sich inzwischen geändert und steht noch nicht im PDF. Speichere es nochmals.";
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
        if (_gespeichertUnter is not { } pfad || _haupt.Dialoge is not { } dialoge)
        {
            return;
        }

        try
        {
            PdfFehler = File.Exists(pfad) && await dialoge.Oeffne(pfad) ? null
                : $"Das PDF lässt sich hier nicht öffnen. Es liegt unter {pfad}.";
        }
        // Was ein fremdes Programm beim Start tut, soll die App nicht beenden.
        catch (Exception e)
        {
            PdfFehler = $"Das PDF lässt sich hier nicht öffnen: {e.Message}";
        }
    }
}
