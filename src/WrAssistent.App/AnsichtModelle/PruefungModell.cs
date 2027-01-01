using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Was die Prüfung nicht beurteilen konnte und warum.</summary>
public sealed record Luecke(string Titel, string Text);

/// <summary>
/// Vergleicht die abgelesenen Werte einer Anlage mit den Sollwerten. Alles, was weder stimmt noch ein
/// Vorschlag ist, steht unter <see cref="Luecken"/>. Solange dort etwas steht, gibt es keine Entwarnung.
/// </summary>
public sealed partial class PruefungModell : ObservableObject, IUngespeichert, IMitEingaben, IDisposable
{
    private readonly HauptModell _haupt;
    private readonly Dienste _dienste;
    private readonly Anlage _anlage;
    private readonly IReadOnlyList<Schritt> _schritte;
    private readonly Sollwertsatz _satz;
    private Pruefstand _stand = null!;
    private bool _geschlossen;

    public PruefungModell(HauptModell haupt, AnlageModell anlage)
    {
        _haupt = haupt;
        _dienste = haupt.Dienste;
        _anlage = anlage.Gespeichert;
        _schritte = Auswahl.Schritte(_dienste.Modul, _anlage.Eckdaten);
        _satz = Auswahl.Berechne(_dienste.Modul, _anlage.Eckdaten);

        var vorgesehen = _dienste.Vorgesehen.Werte(_anlage.Id);
        var ist = _dienste.Anlagen.Istwerte(_anlage.Id).Where(i => !vorgesehen.ContainsKey(i.SollwertId))
            .ToDictionary(i => i.SollwertId, StringComparer.Ordinal);
        var vorgaben = Vorgabewerte.Lies(_dienste, _anlage.Eckdaten, _satz);
        var gruppen = Pruefziele.Baue(_schritte, _satz)
            .Select(g => (g.Schritt, Felder: g.Ziele
                .Select(z => new Pruefwert(z, ist.GetValueOrDefault(z.Id), Hinweis(z, ist, vorgaben, vorgesehen), Speichere, PruefeNeu)).ToList()))
            .ToList();
        Felder = [.. gruppen.SelectMany(g => g.Felder)];
        Wichtigste = [.. Pruefziele.Wichtigste.SelectMany(id => Felder.Where(f => f.Ziel.Id == id))];
        Gruppen =
        [
            .. gruppen.Select(g => new Pruefgruppe(g.Schritt.Titel, $"{g.Schritt.Menue}, {g.Schritt.Seite}",
                    [.. g.Felder.Where(f => !Wichtigste.Contains(f))]))
                .Where(g => g.Felder.Count > 0),
        ];
        MenueUnbestaetigt = new Menuenamen(_dienste.Einstellungen).Wende(_anlage.Eckdaten.ModellId, _schritte)
            .Any(s => s.MenueStatus == RegelStatus.Offen);
        Pruefe();
        Klappe(Vorschlaege.FirstOrDefault(v => v.Entscheid == Entscheid.Offen));
    }

    public IReadOnlyList<Pruefwert> Felder { get; }

    public IReadOnlyList<Pruefwert> Wichtigste { get; }

    public IReadOnlyList<Pruefgruppe> Gruppen { get; }

    public bool MenueUnbestaetigt { get; }

    public IReadOnlyList<Sollwert> Sollwerte => _satz.Werte;

    public IReadOnlyList<Hinweis> Hinweise => _satz.Hinweise;

    [ObservableProperty]
    public partial string Eingabestand { get; private set; } = "";

    [ObservableProperty]
    public partial string Titel { get; private set; } = "";

    [ObservableProperty]
    public partial string Zusammenfassung { get; private set; } = "";

    public ObservableCollection<Vorschlagskarte> Vorschlaege { get; } = [];

    /// <summary>Die Ids aller nicht geprüften Werte.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> NichtGeprueft { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Luecke> Luecken { get; private set; } = [];

    /// <summary>Was mit dem Sollwert übereinstimmt, leer wenn nichts.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatRichtige))]
    public partial string Richtige { get; private set; } = "";

    public bool HatRichtige => Richtige.Length > 0;

    // Bericht

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BerichtText))]
    public partial bool BerichtLaeuft { get; private set; }

    public string BerichtText => BerichtLaeuft ? "Bericht wird erstellt …" : "Prüfbericht als PDF";

    [ObservableProperty]
    public partial string? Berichtsmeldung { get; private set; }

    [ObservableProperty]
    public partial string? Berichtsfehler { get; private set; }

    public void UebernimmEingaben()
    {
        foreach (var feld in Felder)
        {
            feld.Uebernimm();
        }
    }

    public string? Ungespeichert =>
        Felder.FirstOrDefault(f => f.Unklar) is { } feld ? $"Die Eingabe bei «{feld.Name}» ist nicht gespeichert."
        : Vorschlaege.FirstOrDefault(v => v.Ungespeichert) is { } v
            ? $"Die Begründung bei «{v.Feld}» ist noch nicht gespeichert."
        : null;

    public void Dispose() => _geschlossen = true;

    // Der Bericht liest die gespeicherten Werte. Steht eine ungültige Eingabe da, wäre das ein anderer Stand.
    private bool KannBericht => Felder.All(f => !f.HatFehler);

    /// <summary>Ohne festen Ordner fragt der Knopf ohnehin nach dem Ort.</summary>
    public bool HatFestenOrdner => _haupt.PdfOrdner is not null;

    [RelayCommand(CanExecute = nameof(KannBericht))]
    private async Task Bericht(string? wohin)
    {
        UebernimmEingaben();
        Berichtsmeldung = Berichtsfehler = null;
        if (!KannBericht)
        {
            return;
        }

        string? pfad = null;
        try
        {
            var daten = Protokollablage.Pruefung(_dienste, _anlage, _satz, _stand);
            pfad = await Pdfziel.Bestimme(_haupt, "Prüfbericht speichern", daten, wohin == Pdfziel.Woanders);
            if (pfad is null)
            {
                return;
            }

            BerichtLaeuft = true;
            Berichtsfehler = await Task.Run(() => Protokollablage.Speichere(_dienste, daten, pfad));
            Berichtsmeldung = $"Der Prüfbericht ist gespeichert: {pfad}";
        }
        // Jeder Fehler gehört auf die Seite: Sonst glaubt der Installateur, der Bericht sei da.
        catch (Exception e)
        {
            Berichtsfehler = "Der Prüfbericht wurde nicht gespeichert. " + (e is IOException or UnauthorizedAccessException
                ? "Ist die Datei noch offen oder der Ordner nicht erreichbar? " : "") + e.Message;
            if (_geschlossen)
            {
                _haupt.Meldung = Berichtsfehler;
            }
        }
        finally
        {
            BerichtLaeuft = false;
        }
    }

    private string? Speichere(Pruefziel ziel, string? wert) => Versuche(() =>
    {
        var bisher = _dienste.Anlagen.Istwerte(_anlage.Id).FirstOrDefault(i => i.SollwertId == ziel.Id);
        var vorgesehen = bisher is not null && _dienste.Vorgesehen.Werte(_anlage.Id).ContainsKey(ziel.Id);
        // Ein leeres Feld heisst hier nur «nicht abgelesen». Was bei der Anlage steht, bleibt.
        if (vorgesehen && wert is null)
        {
            return;
        }

        // «10.0» statt «10» ist derselbe Wert, ein Entscheid dazu bleibt.
        if (wert is not null && bisher is not null && Werteingabe.Gleich(wert, bisher.Wert))
        {
            wert = bisher.Wert;
        }

        if (wert != bisher?.Wert)
        {
            _dienste.Entscheide.SetzeZurueck(_anlage.Id, ziel.Id);
        }

        if (wert is null)
        {
            _dienste.Anlagen.LoescheIstwert(_anlage.Id, ziel.Id);
        }
        else if (wert != bisher?.Wert || bisher.Herkunft != Herkunft.Abgetippt || vorgesehen)
        {
            _dienste.Anlagen.SpeichereIstwert(
                new Istwert(_anlage.Id, ziel.Id, wert, _dienste.Jetzt, Herkunft.Abgetippt));
            _dienste.Vorgesehen.Vergiss(_anlage.Id, ziel.Id);
        }

        _dienste.Eckdatenwechsel.Bestaetigt(_anlage.Id, ziel.Id);
    });

    // Bei Niedervolt ist es am Gerät dasselbe Feld. Geprüft ist es trotzdem erst, wenn es jemand abliest.
    private static string Hinweis(Pruefziel ziel, Dictionary<string, Istwert> ist,
        IReadOnlyDictionary<string, Vorgabe> vorgaben, IReadOnlyDictionary<string, Istwert> vorgesehen) => string.Join(" ", new[]
        {
            vorgesehen.GetValueOrDefault(ziel.Id) is { } geplant
                ? $"Bei der Anlage eingetragen: {Anzeige.Wert(geplant.Wert, ziel.Einheit)}. Lies den Wert am Gerät ab."
                : "",
            ziel.Id == Pruefziele.Betriebsstrom && ist.GetValueOrDefault(Pruefziele.Inbetriebnahmestrom) is { } i
                ? $"Bei der Inbetriebnahme gespeichert: {Anzeige.Wert(i.Wert, ziel.Einheit)}. Lies den heutigen Wert ab."
                : "",
            vorgaben.GetValueOrDefault(ziel.Id) is { } v
                ? $"{Vorgabewerte.Text(v, ziel.Einheit)}. Das ist kein Sollwert, die App kann den Wert nicht prüfen."
                : "",
        }.Where(t => t.Length > 0));

    private void PruefeNeu()
    {
        if (Versuche(Pruefe) is null)
        {
            return;
        }

        // Was noch dasteht, gehört zu einem alten Stand. Es darf nicht als Ergebnis durchgehen.
        Titel = "Prüfung nicht möglich";
        Zusammenfassung = "Die gespeicherten Werte lassen sich nicht lesen. Die App ändert am Gerät nichts.";
        Vorschlaege.Clear();
        Richtige = "";
    }

    private void Pruefe()
    {
        // Was gerade getippt wird, ist noch nicht geprüft. Der Vorschlag zum bisherigen Wert bleibt so lange stehen.
        var unklar = Felder.Where(f => f.Unklar).ToDictionary(f => f.Ziel.Id, f => f.HatFehler, StringComparer.Ordinal);
        var ergebnis = _stand = Pruefstand.Lies(_dienste, _anlage)
            ?? throw new InvalidOperationException("Ohne vollständige Eckdaten gibt es keine Prüfung.");
        var ist = ergebnis.Ist;
        NichtGeprueft = [.. ergebnis.NichtGeprueft, .. unklar.Keys.Except(ergebnis.NichtGeprueft)];
        foreach (var feld in Felder)
        {
            feld.Nochmals = ergebnis.Nochmals.Contains(feld.Ziel.Id);
        }

        Vorschlaege.Uebernimm(BaueKarten(ergebnis.Vorschlaege));

        var auffaellig = NichtGeprueft.Concat(ergebnis.Vorschlaege.Select(v => v.SollwertId))
            .ToHashSet(StringComparer.Ordinal);
        Richtige = string.Join(", ", Felder.Where(f => !auffaellig.Contains(f.Ziel.Id)).Select(f => f.Name));
        Luecken = BaueLuecken(ergebnis, unklar);
        Eingabestand = $"{Felder.Count(f => ist.ContainsKey(f.Ziel.Id))} von {Felder.Count} Werten eingetragen";
        Titel = Vorschlaege.Count == 1 ? "1 Vorschlag"
            : Vorschlaege.Count > 1 ? $"{Vorschlaege.Count} Vorschläge"
            : NichtGeprueft.Count == 0 && Luecken.Count == 0 ? "Alles in Ordnung"
            : Richtige.Length == 0 ? "Noch nichts geprüft"
            : "Noch nicht alles geprüft";
        FasseZusammen();
        Berichtsmeldung = null;
        BerichtCommand.NotifyCanExecuteChanged();
    }

    // Unveränderte Karten bleiben, damit eine angefangene Begründung nicht verloren geht.
    private List<Vorschlagskarte> BaueKarten(IReadOnlyList<Vorschlag> vorschlaege)
    {
        var gueltig = _dienste.Entscheide.Gueltige(_anlage.Id, _satz, vorschlaege);
        var karten = new List<Vorschlagskarte>();
        foreach (var v in vorschlaege)
        {
            var bisher = Vorschlaege.FirstOrDefault(k => k.Vorschlag.SollwertId == v.SollwertId);
            var karte = bisher?.Vorschlag == v ? bisher
                : new Vorschlagskarte(v, Name(v.SollwertId), _satz.Werte.First(w => w.Id == v.SollwertId).Einheit,
                    Entscheide, k => Klappe(k.Aufgeklappt ? null : k))
                {
                    Aufgeklappt = bisher?.Aufgeklappt ?? Vorschlaege.All(k => !k.Aufgeklappt),
                    Begruendung = bisher?.Begruendung ?? "",
                };
            if (karte != bisher || !karte.Ungespeichert)
            {
                karte.Zeige(gueltig.GetValueOrDefault(v.SollwertId));
            }

            karten.Add(karte);
        }

        return karten;
    }

    private List<Luecke> BaueLuecken(Pruefstand stand, Dictionary<string, bool> unklar)
    {
        var offen = Felder.Where(f => f.Ziel.SollOffen).Select(f => f.Ziel.Id).ToHashSet(StringComparer.Ordinal);
        var bekannt = Felder.Select(f => f.Ziel.Id).ToHashSet(StringComparer.Ordinal);
        string Grund(string id) =>
            !bekannt.Contains(id) ? "Dafür gibt es keine Regel"
            : unklar.TryGetValue(id, out var ungueltig) ? ungueltig ? "Die Eingabe ist ungültig" : "Die Eingabe ist noch nicht übernommen"
            : stand.Nochmals.Contains(id) ? "Nochmals prüfen, seit dem Eintippen haben sich die Eckdaten geändert"
            : offen.Contains(id) ? "Der Sollwert ist für dieses Gerät noch offen"
            : id == "solar.max" && _anlage.Eckdaten.Wp == 0 ? "Bei den Eckdaten fehlt die Leistung der Solarmodule"
            : !stand.Ist.ContainsKey(id) ? "Noch nicht abgelesen"
            : "Der Wert lässt sich nicht beurteilen";
        return [.. NichtGeprueft.GroupBy(Grund).Select(g => new Luecke(g.Key, string.Join(", ", g.Select(Name))))];
    }

    private string Name(string id) =>
        Felder.FirstOrDefault(f => f.Ziel.Id == id)?.Name ?? Pruefziele.Name(id, id);

    private string? Entscheide(Vorschlagskarte karte, Entscheid entscheid, string begruendung)
    {
        var fehler = Versuche(() => _dienste.Entscheide.Speichere(_anlage.Id, karte.Vorschlag, entscheid, begruendung));
        if (fehler is not null)
        {
            return fehler;
        }

        karte.Zeige(new Entscheidung(_anlage.Id, karte.Vorschlag.SollwertId, entscheid, begruendung));
        FasseZusammen();
        if (entscheid == Entscheid.Angenommen)
        {
            Klappe(Vorschlaege.FirstOrDefault(v => v.Entscheid == Entscheid.Offen));
        }

        return null;
    }

    private void FasseZusammen()
    {
        var entschieden = Vorschlaege.Count(v => v.Entscheid != Entscheid.Offen);
        var teile = new List<string>();
        if (Vorschlaege.Count > 0)
        {
            teile.Add($"{entschieden} von {Vorschlaege.Count} entschieden.");
        }

        if (NichtGeprueft.Count > 0)
        {
            teile.Add(NichtGeprueft.Count == 1 ? "1 Wert ist nicht geprüft." : $"{NichtGeprueft.Count} Werte sind nicht geprüft.");
        }
        else if (Vorschlaege.Count == 0)
        {
            teile.Add("Alle Werte sind geprüft und entsprechen den Regeln.");
        }

        if (Vorschlaege.Any(v => v.Entscheid == Entscheid.Angenommen))
        {
            teile.Add("Stelle Angenommenes am Gerät um und trage den neuen Wert ein.");
        }

        if (!KannBericht)
        {
            teile.Add("Korrigiere zuerst die ungültige Eingabe, dann lässt sich der Prüfbericht speichern.");
        }

        teile.Add("Die App ändert am Gerät nichts.");
        Zusammenfassung = string.Join(" ", teile);
    }

    // Es ist immer höchstens ein Vorschlag offen.
    private void Klappe(Vorschlagskarte? karte)
    {
        foreach (var v in Vorschlaege)
        {
            v.Aufgeklappt = v == karte;
        }
    }

    private static string? Versuche(Action aktion)
    {
        try
        {
            aktion();
            return null;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return $"Nicht gespeichert: {e.Message}";
        }
    }
}
