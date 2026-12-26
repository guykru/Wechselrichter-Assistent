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
public sealed partial class PruefungModell : ObservableObject, IUngespeichert, IDisposable
{
    // Die Sperre schaltet das Gerät nach einigen Minuten selbst wieder ein. Sie ist keine Einstellung.
    private const string Sperre = "sperre";
    private const string Generator = "generator";

    private readonly HauptModell _haupt;
    private readonly Dienste _dienste;
    private readonly Anlage _anlage;
    private readonly IReadOnlyList<Schritt> _schritte;
    private readonly Sollwertsatz _satz;
    private readonly Pruefentscheide _entscheide;
    private bool _geschlossen;

    public PruefungModell(HauptModell haupt, AnlageModell anlage)
    {
        _haupt = haupt;
        _dienste = haupt.Dienste;
        _anlage = anlage.Gespeichert;
        _schritte = _dienste.Modul.Schritte(_anlage.Eckdaten);
        _satz = _dienste.Modul.Berechne(_anlage.Eckdaten);
        _entscheide = new Pruefentscheide(_dienste.Anlagen, _dienste.Einstellungen);

        var ist = _dienste.Anlagen.Istwerte(_anlage.Id).ToDictionary(i => i.SollwertId, StringComparer.Ordinal);
        var gruppen = Pruefziele.Baue(_schritte, _satz)
            .Select(g => (g.Schritt, Felder: g.Ziele
                .Select(z => new Pruefwert(z, ist.GetValueOrDefault(z.Id), Speichere, PruefeNeu)).ToList()))
            .ToList();
        Felder = [.. gruppen.SelectMany(g => g.Felder)];
        Wichtigste = [.. Pruefziele.Wichtigste.SelectMany(id => Felder.Where(f => f.Ziel.Id == id))];
        Gruppen =
        [
            .. gruppen.Select(g => new Pruefgruppe(g.Schritt.Titel, $"{g.Schritt.Menue}, {g.Schritt.Seite}",
                    [.. g.Felder.Where(f => !Wichtigste.Contains(f))]))
                .Where(g => g.Felder.Count > 0),
        ];
        MenueUnbestaetigt = _schritte.Any(s => s.MenueStatus == RegelStatus.Offen);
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

    [ObservableProperty]
    public partial IReadOnlyList<Vorschlagskarte> Vorschlaege { get; private set; } = [];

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

    public string? Ungespeichert =>
        Felder.FirstOrDefault(f => f.HatFehler) is { } feld ? $"Die Eingabe bei «{feld.Name}» ist nicht gespeichert."
        : Vorschlaege.FirstOrDefault(v => v.Ungespeichert) is { } v
            ? $"Die Begründung bei «{v.Feld}» ist noch nicht gespeichert."
        : null;

    public void Dispose() => _geschlossen = true;

    // Der Bericht liest die gespeicherten Werte. Steht eine ungültige Eingabe da, wäre das ein anderer Stand.
    private bool KannBericht => Felder.All(f => !f.HatFehler);

    [RelayCommand(CanExecute = nameof(KannBericht))]
    private async Task Bericht()
    {
        Berichtsmeldung = Berichtsfehler = null;
        string? pfad = null;
        try
        {
            var daten = Berichtsdaten();
            pfad = _haupt.Dialoge is { } dialoge
                ? await dialoge.SpeicherePdf("Prüfbericht speichern", ProtokollErsteller.Dateiname(daten))
                : null;
            if (pfad is null)
            {
                return;
            }

            BerichtLaeuft = true;
            await Task.Run(() => Pruefbericht.Schreibe(daten, pfad));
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

    private ProtokollDaten Berichtsdaten() => Pruefbericht.Daten(_dienste, _anlage, _satz, _schritte,
        [.. _dienste.Anlagen.Istwerte(_anlage.Id).Where(i => i.SollwertId != Sperre)],
        [.. _entscheide.Gueltige(_anlage.Id, [.. Vorschlaege.Select(v => v.Vorschlag)]).Values],
        [.. Vorschlaege.Select(v => v.Vorschlag)], NichtGeprueft);

    private string? Speichere(Pruefziel ziel, string? wert) => Versuche(() =>
    {
        var bisher = _dienste.Anlagen.Istwerte(_anlage.Id).FirstOrDefault(i => i.SollwertId == ziel.Id);
        if (wert != bisher?.Wert)
        {
            _entscheide.SetzeZurueck(_anlage.Id, ziel.Id);
        }

        if (wert is null)
        {
            _dienste.Anlagen.LoescheIstwert(_anlage.Id, ziel.Id);
        }
        else if (wert != bisher?.Wert || bisher.Herkunft != Herkunft.Abgetippt)
        {
            _dienste.Anlagen.SpeichereIstwert(
                new Istwert(_anlage.Id, ziel.Id, wert, _dienste.Jetzt, Herkunft.Abgetippt));
        }
    });

    private void PruefeNeu()
    {
        if (Versuche(Pruefe) is null)
        {
            return;
        }

        // Was noch dasteht, gehört zu einem alten Stand. Es darf nicht als Ergebnis durchgehen.
        Titel = "Prüfung nicht möglich";
        Zusammenfassung = "Die gespeicherten Werte lassen sich nicht lesen. Die App ändert am Gerät nichts.";
        Vorschlaege = [];
        Richtige = "";
    }

    private void Pruefe()
    {
        var ungueltig = Felder.Where(f => f.HatFehler).Select(f => f.Ziel.Id).ToHashSet(StringComparer.Ordinal);
        var ist = _dienste.Anlagen.Istwerte(_anlage.Id)
            .Where(i => i.SollwertId != Sperre && !ungueltig.Contains(i.SollwertId))
            .ToDictionary(i => i.SollwertId, i => i.Wert, StringComparer.Ordinal);
        var ergebnis = _dienste.Modul.Pruefe(_anlage.Eckdaten, ist);

        // Für den Betrieb mit Generator gibt es keine Regeln, darum ist er nie geprüft.
        NichtGeprueft = _anlage.Eckdaten.Generator && !ergebnis.NichtGeprueft.Contains(Generator)
            ? [.. ergebnis.NichtGeprueft, Generator]
            : ergebnis.NichtGeprueft;
        Vorschlaege = BaueKarten(ergebnis.Vorschlaege);

        var auffaellig = NichtGeprueft.Concat(ergebnis.Vorschlaege.Select(v => v.SollwertId))
            .ToHashSet(StringComparer.Ordinal);
        Richtige = string.Join(", ", Felder.Where(f => !auffaellig.Contains(f.Ziel.Id)).Select(f => f.Name));
        Luecken = BaueLuecken(ist, ungueltig);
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
        var gueltig = _entscheide.Gueltige(_anlage.Id, vorschlaege);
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

    private List<Luecke> BaueLuecken(Dictionary<string, string> ist, HashSet<string> ungueltig)
    {
        var offen = Felder.Where(f => f.Ziel.SollOffen).Select(f => f.Ziel.Id).ToHashSet(StringComparer.Ordinal);
        var bekannt = Felder.Select(f => f.Ziel.Id).ToHashSet(StringComparer.Ordinal);
        string Grund(string id) =>
            !bekannt.Contains(id) ? "Dafür gibt es keine Regel"
            : offen.Contains(id) ? "Der Sollwert ist für dieses Gerät noch offen"
            : id == "solar.max" && _anlage.Eckdaten.Wp == 0 ? "Bei den Eckdaten fehlt die Leistung der Solarmodule"
            : ungueltig.Contains(id) ? "Die Eingabe ist ungültig"
            : !ist.ContainsKey(id) ? "Noch nicht abgelesen"
            : "Der Wert lässt sich nicht beurteilen";
        return [.. NichtGeprueft.GroupBy(Grund).Select(g => new Luecke(g.Key, string.Join(", ", g.Select(Name))))];
    }

    private string Name(string id) =>
        Felder.FirstOrDefault(f => f.Ziel.Id == id)?.Name ?? Pruefziele.Name(id, id);

    private string? Entscheide(Vorschlagskarte karte, Entscheid entscheid, string begruendung)
    {
        var fehler = Versuche(() => _entscheide.Speichere(_anlage.Id, karte.Vorschlag, entscheid, begruendung));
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
