using System.Globalization;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Protokoll;
using WrAssistent.Verbindung;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Einstellung, die heute anders ist als früher. Der Installateur sagt, ob das so sein soll.</summary>
public sealed partial class Aenderungskarte(Vergleichszeile zeile, Action geaendert) : ObservableObject
{
    public string SollwertId => zeile.SollwertId;

    public string Name => zeile.Name;

    public string Seite => zeile.Seite;

    public string Frueher => zeile.Frueher;

    public string Heute => zeile.Heute;

    internal string? Wert => zeile.Wert;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstOffen), nameof(IstBeurteilt), nameof(Urteil), nameof(Hinweis))]
    public partial Aenderungsentscheid Entscheid { get; set; }

    public bool IstOffen => Entscheid == Aenderungsentscheid.Offen;

    public bool IstBeurteilt => !IstOffen;

    public string Urteil => Entscheid switch
    {
        Aenderungsentscheid.Gewollt => "Ist so gewollt",
        Aenderungsentscheid.Zurueckgestellt => "Stelle ich am Display zurück",
        _ => "",
    };

    /// <summary>Was am Gerät zu tun ist. Die App stellt nichts zurück.</summary>
    public string? Hinweis => Entscheid == Aenderungsentscheid.Zurueckgestellt
        ? $"Die App ändert nichts am Gerät. Stelle «{Name}» am Display unter {Seite} auf {Frueher} und lies danach neu aus."
        : null;

    partial void OnEntscheidChanged(Aenderungsentscheid value) => geaendert();

    [RelayCommand]
    private void Gewollt() => Entscheid = Aenderungsentscheid.Gewollt;

    [RelayCommand]
    private void Zurueck() => Entscheid = Aenderungsentscheid.Zurueckgestellt;

    [RelayCommand]
    private void Aendern() => Entscheid = Aenderungsentscheid.Offen;
}

/// <summary>Etwas, das der Installateur am Gerät selbst ansieht und abhakt.</summary>
/// <param name="eigener">Aus seiner eigenen Liste, nicht aus den Einstellungen des Geräts.</param>
public sealed partial class Punktzeile(string text, bool eigener, Action geaendert) : ObservableObject
{
    public string Text => text;

    public bool Eigener => eigener;

    [ObservableProperty]
    public partial bool Abgehakt { get; set; }

    partial void OnAbgehaktChanged(bool value) => geaendert();
}

public sealed record Ergebniswahl(string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Die Jahreskontrolle einer Anlage: Gerät auslesen, mit dem früheren Stand vergleichen, am Gerät ansehen, was
/// sich nicht lesen lässt, und einen Bericht ablegen. Gespeichert wird erst beim Abschluss. Auf das Gerät
/// schreibt hier nichts.
/// </summary>
public sealed partial class KontrolleModell : ObservableObject, IDisposable, IUngespeichert
{
    internal const string PunkteSchluessel = "kontrolle.punkte";

    // «Annahme, offen»: Was der Installateur sonst ansieht, legt er selbst fest. Das ist nur der Anfang.
    internal static readonly IReadOnlyList<string> Vorgabepunkte =
    [
        "Gerät und Kabel: keine sichtbaren Schäden, Anschlüsse fest",
        "Lüftung: Kühlrippen und Lüfter frei und sauber",
        "Notstrom: Ausgang liefert Strom ohne Netz",
    ];

    // Ab hier lohnt es sich, die Uhr zu stellen, wie in der Geräteinfo.
    private static readonly TimeSpan Uhrgrenze = TimeSpan.FromMinutes(5);

    private enum Stufe { Start, Ergebnis, Abschluss }

    private readonly HauptModell _haupt;
    private readonly AnlageModell _anlage;
    private readonly Geraetezugang _zugang;
    private readonly Verbindungsangaben? _angaben;
    private readonly CancellationTokenSource _ende = new();
    private Kontrollstand? _stand;
    private Geraet? _geraet;
    private IReadOnlyDictionary<string, string> _frueher = new Dictionary<string, string>();
    private Ergebniswahl _vorschlag;
    private bool _meldungenFehlen;

    public KontrolleModell(HauptModell haupt, AnlageModell anlage, Geraetezugang zugang)
    {
        _haupt = haupt;
        _anlage = anlage;
        _zugang = zugang;
        _angaben = haupt.Dienste.Anlagen.Verbindungsangaben(anlage.Id);
        BrauchtVerbindung = _angaben?.Ip is null;
        Ergebnis = _vorschlag = Ergebnisse[0];
        EigenePunkteText = string.Join("\n", EigenePunkte());
        LetzteKontrolle = LiesLetzte();
    }

    /// <summary>Für diese Anlage ist noch kein Gerät bekannt.</summary>
    public bool BrauchtVerbindung { get; }

    public string Anlagenname => _anlage.Gespeichert.Name;

    [ObservableProperty]
    public partial string LetzteKontrolle { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtStart), nameof(ZeigtErgebnis), nameof(ZeigtAbschluss), nameof(Ungespeichert))]
    private partial Stufe Schritt { get; set; }

    public bool ZeigtStart => Schritt == Stufe.Start;

    public bool ZeigtErgebnis => Schritt == Stufe.Ergebnis;

    public bool ZeigtAbschluss => Schritt == Stufe.Abschluss;

    public string? Ungespeichert => ZeigtStart ? null
        : "Die Kontrolle ist noch nicht abgeschlossen. Was du gelesen und beurteilt hast, geht verloren.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LiesCommand), nameof(SchliesseAbCommand))]
    public partial bool Liest { get; private set; }

    [ObservableProperty]
    public partial Hilfe? Hilfe { get; private set; }

    /// <summary>Gesetzt, wenn Gerät und Anlage nicht zusammenpassen. Dann wird nichts verglichen.</summary>
    [ObservableProperty]
    public partial string? Sperre { get; private set; }

    /// <summary>Das Gerät hat nicht alles geliefert. Was fehlt, steht als «nicht gelesen» da.</summary>
    [ObservableProperty]
    public partial bool Unvollstaendig { get; private set; }

    [ObservableProperty]
    public partial string Titel { get; private set; } = "";

    [ObservableProperty]
    public partial string Vergleichstext { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatAenderungen))]
    public partial IReadOnlyList<Aenderungskarte> Aenderungen { get; private set; } = [];

    public bool HatAenderungen => Aenderungen.Count > 0;

    /// <summary>Null, wenn die Firmware gleich ist oder kein früherer Stand bekannt.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFirmware))]
    public partial string? Firmware { get; private set; }

    public bool HatFirmware => Firmware is not null;

    [ObservableProperty]
    public partial IReadOnlyList<Vergleichszeile> Zeilen { get; private set; } = [];

    [ObservableProperty]
    public partial bool ZeigtVergleich { get; set; }

    /// <summary>Gesetzt, wenn die App für dieses Modell keine Einstellung vergleichen darf.</summary>
    [ObservableProperty]
    public partial string? OhneVergleich { get; private set; }

    [ObservableProperty]
    public partial string Meldungstitel { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatMeldungen))]
    public partial IReadOnlyList<Geraetemeldung> Meldungen { get; private set; } = [];

    public bool HatMeldungen => Meldungen.Count > 0;

    [ObservableProperty]
    public partial IReadOnlyList<Infozeile> Batterie { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Infozeile> Geraet { get; private set; } = [];

    [ObservableProperty]
    public partial string Uhrvergleich { get; private set; } = "";

    [ObservableProperty]
    public partial bool UhrFalsch { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatSeither), nameof(HatZaehler))]
    public partial IReadOnlyList<Zaehlerzeile> Zaehler { get; private set; } = [];

    public bool HatZaehler => Zaehler.Count > 0;

    public bool HatSeither => Zaehler.Any(z => z.Seither.Length > 0);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Punktestand))]
    public partial IReadOnlyList<Punktzeile> Punkte { get; private set; } = [];

    public string Punktestand => $"{Punkte.Count(p => p.Abgehakt)} von {Punkte.Count} abgehakt";

    /// <summary>Die eigene Liste, ein Punkt je Zeile.</summary>
    [ObservableProperty]
    public partial string EigenePunkteText { get; set; }

    [ObservableProperty]
    public partial bool PunkteOffen { get; set; }

    public IReadOnlyList<Ergebniswahl> Ergebnisse { get; } =
        [new("In Ordnung"), new("In Ordnung mit Bemerkungen"), new("Nacharbeit nötig")];

    [ObservableProperty]
    public partial Ergebniswahl Ergebnis { get; set; }

    [ObservableProperty]
    public partial string Bemerkung { get; set; } = "";

    /// <summary>Nur eine Anlage mit Kunde kann erinnern: Erinnerungen gehören zum Kunden.</summary>
    public bool KannErinnern => KundeId is not null;

    [ObservableProperty]
    public partial bool Erinnern { get; set; } = true;

    public string Erinnerungstext =>
        $"In einem Jahr erinnern, am {NaechsteKontrolle.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}";

    public bool HatFestenOrdner => _haupt.PdfOrdner is not null;

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    /// <summary>Gesetzt nach dem Abschluss, bis die nächste Kontrolle beginnt.</summary>
    [ObservableProperty]
    public partial string? Abgeschlossen { get; private set; }

    private Guid? KundeId => _haupt.Dienste.Kunden.Zuordnung().TryGetValue(_anlage.Id, out var id) ? id : null;

    private DateOnly NaechsteKontrolle => DateOnly.FromDateTime(_haupt.Dienste.Jetzt.Date.AddYears(1));

    public void Dispose() => _ende.Cancel();

    [RelayCommand]
    private void ZumAuslesen() => _haupt.OeffneReiter(ReiterId.Auslesen);

    [RelayCommand]
    private void ZumAbschluss()
    {
        // Solange der Installateur nicht selbst gewählt hat, folgt das Ergebnis dem, was offen ist.
        // Was die App nicht lesen konnte, ist nicht «In Ordnung».
        var vorschlag = Meldungen.Any(m => m.Fehler) ? Ergebnisse[2]
            : !HatAenderungen && !HatFirmware && !HatMeldungen && !_meldungenFehlen && !UhrFalsch
                && Punkte.All(p => p.Abgehakt) ? Ergebnisse[0]
            : Ergebnisse[1];
        if (Ergebnis == _vorschlag)
        {
            Ergebnis = vorschlag;
        }

        _vorschlag = vorschlag;
        Fehler = null;
        Schritt = Stufe.Abschluss;
    }

    [RelayCommand]
    private void ZurKontrolle() => Schritt = Stufe.Ergebnis;

    [RelayCommand]
    private void SchalteVergleich() => ZeigtVergleich = !ZeigtVergleich;

    [RelayCommand]
    private void SchaltePunkte() => PunkteOffen = !PunkteOffen;

    [RelayCommand]
    private void SpeicherePunkte()
    {
        var punkte = EigenePunkteText.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries
            | StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        try
        {
            _haupt.Dienste.Einstellungen.Setze(PunkteSchluessel, string.Join("\n", punkte));
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Die Liste ist nicht gespeichert: {e.Message}";
            return;
        }

        EigenePunkteText = string.Join("\n", punkte);
        PunkteOffen = false;
        BauePunkte(punkte);
    }

    private IReadOnlyList<string> EigenePunkte()
    {
        try
        {
            return _haupt.Dienste.Einstellungen.Lies(PunkteSchluessel) is { } text
                ? text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                : Vorgabepunkte;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return Vorgabepunkte;
        }
    }

    private void BauePunkte(IReadOnlyList<string> eigene)
    {
        var abgehakt = Punkte.Where(p => p.Abgehakt).Select(p => p.Text).ToHashSet(StringComparer.Ordinal);
        Punkte =
        [
            .. Kontrollvergleich.Punkte(Zeilen).Select(t => Baue(t, eigener: false)),
            .. eigene.Select(t => Baue(t, eigener: true)),
        ];

        Punktzeile Baue(string text, bool eigener) =>
            new(text, eigener, () => OnPropertyChanged(nameof(Punktestand))) { Abgehakt = abgehakt.Contains(text) };
    }

    private string LiesLetzte()
    {
        try
        {
            return _haupt.Dienste.Kontrollen.Letzte(_anlage.Id) is { } letzte
                ? $"Letzte Kontrolle am {Tag(letzte.Zeit)}."
                : "Noch keine Kontrolle.";
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return "";
        }
    }

    private static string Tag(DateTimeOffset zeit) => zeit.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private bool KannLesen => !Liest && !BrauchtVerbindung;

    [RelayCommand(CanExecute = nameof(KannLesen))]
    private async Task Lies()
    {
        var ct = _ende.Token;
        Liest = true;
        Hilfe = null;
        Sperre = null;
        Abgeschlossen = null;
        try
        {
            var versuch = await _zugang.VerbindeAsync(null, _angaben!, ct);
            await using var sitzung = versuch.Sitzung;
            ct.ThrowIfCancellationRequested();
            if (sitzung?.Geraet.ModellId is null)
            {
                Hilfe = versuch.Hilfe ?? new Hilfe("Das Gerät antwortet nicht.", []);
                return;
            }

            var auslesung = await sitzung.LiesAsync(ct);
            Geraeteinfo? info = null;
            try
            {
                info = await sitzung.InfoAsync(ct);
            }
            catch (VerbindungsFehler)
            {
                // Die Einstellungen sind da. Der Zustand fehlt dann im Bericht.
            }

            ct.ThrowIfCancellationRequested();
            Zeige(auslesung, info);
        }
        catch (OperationCanceledException)
        {
            // Seite verlassen.
        }
        catch (Exception e) when (e is VerbindungsFehler or SocketException)
        {
            Hilfe = new Hilfe(e is VerbindungsFehler
                ? "Das Gerät meldet sich, liefert aber keine Einstellungen."
                : Systemtexte.Hier.KeinNetz, []);
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Hilfe = new Hilfe($"Der frühere Stand lässt sich nicht lesen: {e.Message}", []);
        }
        finally
        {
            Liest = false;
        }
    }

    private void Zeige(Auslesung auslesung, Geraeteinfo? info)
    {
        var dienste = _haupt.Dienste;
        var geraet = auslesung.Geraet;
        var anlage = _anlage.Gespeichert;
        const string Klaeren = " Kläre das zuerst unter «Gerät auslesen».";
        Sperre = Seriennummern.Warnung(anlage.Seriennummer, geraet.Seriennummer) is { } warnung ? warnung + Klaeren
            : anlage.Eckdaten.ModellId != geraet.ModellId
                ? $"Das Gerät ist ein {dienste.Modul.Modelle.First(m => m.Id == geraet.ModellId).Name}, in den Eckdaten "
                    + $"steht {(anlage.Eckdaten.ModellId.Length == 0 ? "noch kein Modell" : Anzeige.Geraet(dienste.Modul, anlage.Eckdaten))}."
                    + Klaeren
            : null;
        if (Sperre is not null)
        {
            Leere();
            return;
        }

        var letzte = dienste.Kontrollen.Letzte(anlage.Id);
        var frueher = letzte is null ? null : Kontrollstand.Lies(letzte.Stand);
        // Was nur bei der Anlage eingetippt ist, stand nie am Gerät und ist kein früherer Stand.
        var vorgesehen = dienste.Vorgesehen.Werte(anlage.Id);
        var gespeichert = frueher?.Werte
            ?? dienste.Anlagen.Istwerte(anlage.Id).Where(i => !vorgesehen.ContainsKey(i.SollwertId))
                .ToDictionary(i => i.SollwertId, i => i.Wert, StringComparer.Ordinal);

        _frueher = gespeichert;
        var urteile = Aenderungen.Where(a => a.IstBeurteilt).ToDictionary(a => (a.SollwertId, a.Wert), a => a.Entscheid);
        Zeilen = Kontrollvergleich.Baue(auslesung.Werte, Menueorte.Lies(_anlage.Schritte), gespeichert,
            Registerkarte.Eingebettet.VonHand);
        Aenderungen = [.. Zeilen.Where(z => z.IstGeaendert).Select(z => new Aenderungskarte(z, Betitle)
        {
            Entscheid = urteile.GetValueOrDefault((z.SollwertId, z.Wert)),
        })];
        OhneVergleich = Zeilen.Any(z => !z.AmDisplay) ? null
            : "Bei diesem Modell sind die gelesenen Werte noch nicht mit dem Display abgeglichen. Die App vergleicht "
                + "darum keine Einstellung. Sieh sie am Display an und hake sie unten ab.";

        var alteFirmware = frueher?.Firmware ?? anlage.Firmware.Trim();
        Firmware = alteFirmware.Length == 0 || geraet.Firmware.Length == 0 || alteFirmware == geraet.Firmware ? null
            : $"Die Firmware ist neu {geraet.Firmware}, früher war sie {alteFirmware}.";

        var jetzt = dienste.Jetzt;
        Vergleichstext = $"Ausgelesen um {jetzt.ToString("HH:mm", CultureInfo.InvariantCulture)}. "
            + (frueher is not null ? $"Verglichen mit der Kontrolle vom {Tag(letzte!.Zeit)}."
                : gespeichert.Count > 0 ? "Verglichen mit den gespeicherten Werten der Anlage."
                : "Es gibt noch keinen früheren Stand. Die App merkt sich den von heute für das nächste Mal.");

        Unvollstaendig = info is null || info.Fehler.Count > 0;
        Meldungen = info?.Meldungen ?? [];
        _meldungenFehlen = info?.Meldungen is null;
        Meldungstitel = _meldungenFehlen ? "Meldungen nicht gelesen" : Zaehle(Meldungen);
        Batterie = info?.Gruppen.FirstOrDefault(g => g.Titel == "Batterie")?.Zeilen ?? [];
        Geraet = info?.Gruppen.FirstOrDefault(g => g.Titel == "Zustand")?.Zeilen ?? [];
        var abweichung = info?.Uhr - jetzt.DateTime;
        UhrFalsch = abweichung?.Duration() > Uhrgrenze;
        Uhrvergleich = abweichung is { } a ? Kontrollvergleich.Uhr(a) : Geraeteinfo.NichtGelesen;
        Zaehler = Kontrollvergleich.Zaehler(info?.Energie ?? [], frueher?.Zaehler);

        _geraet = geraet;
        _stand = new Kontrollstand(
            Zeilen.Where(z => z.Wert is not null).ToDictionary(z => z.SollwertId, z => z.Wert!, StringComparer.Ordinal),
            geraet.Firmware,
            Zaehler.Where(z => z.Heute != Geraeteinfo.NichtGelesen).ToDictionary(z => z.Name, z => z.Heute));
        BauePunkte(EigenePunkte());
        Betitle();
        if (ZeigtStart)
        {
            Schritt = Stufe.Ergebnis;
        }
    }

    private void Leere()
    {
        Zeilen = [];
        Aenderungen = [];
        Punkte = [];
        Zaehler = [];
        Firmware = null;
        _stand = null;
        Schritt = Stufe.Start;
    }

    private void Betitle()
    {
        var offen = Aenderungen.Count(a => a.IstOffen);
        Titel = Aenderungen.Count == 0 ? "Keine Einstellung ist anders"
            : offen == 0 ? "Alle Änderungen beurteilt"
            : offen < Aenderungen.Count ? $"{offen} von {Aenderungen.Count} Änderungen noch offen"
            : offen == 1 ? "1 Einstellung ist anders"
            : $"{offen} Einstellungen sind anders";
    }

    private static string Zaehle(IReadOnlyList<Geraetemeldung> meldungen)
    {
        var fehler = meldungen.Count(m => m.Fehler);
        var warnungen = meldungen.Count - fehler;
        var warntext = warnungen == 1 ? "1 Warnung" : $"{warnungen} Warnungen";
        return (fehler, warnungen) switch
        {
            (0, 0) => "Keine Warnungen und keine Fehler",
            (_, 0) => $"{fehler} Fehler",
            (0, _) => warntext,
            _ => $"{fehler} Fehler, {warntext}",
        };
    }

    private bool KannAbschliessen => !Liest;

    /// <param name="wohin"><see cref="Pdfziel.Woanders"/>: nach dem Ort fragen, auch wenn ein fester Ordner gilt.</param>
    [RelayCommand(CanExecute = nameof(KannAbschliessen))]
    private async Task SchliesseAb(string? wohin)
    {
        if (_stand is not { } stand)
        {
            return;
        }

        Fehler = null;
        var dienste = _haupt.Dienste;
        var daten = BaueBericht();
        var name = KontrollberichtErsteller.Dateiname(daten);
        string? ziel;
        byte[] pdf;
        try
        {
            ziel = await Pdfziel.Bestimme(_haupt, "Kontrollbericht speichern", name, wohin == Pdfziel.Woanders);
            if (ziel is null)
            {
                return;
            }

            pdf = await Task.Run(() =>
            {
                using var strom = new MemoryStream();
                new KontrollberichtErsteller().Schreibe(daten, strom);
                var inhalt = strom.ToArray();
                Dateiablage.Schreibe(ziel, datei => datei.Write(inhalt));
                return inhalt;
            });
        }
        // Am häufigsten ist das alte PDF noch offen. Jeder andere Fehler soll die App auch nicht beenden.
        catch (Exception e)
        {
            Fehler = "Das PDF ist nicht gespeichert. Ist ein PDF mit diesem Namen noch geöffnet, schliesse es "
                + $"zuerst. Sonst wähle einen anderen Ordner. ({e.Message})";
            return;
        }

        try
        {
            var geaendert = daten.Aenderungen.Count(a => a.Entscheid != Aenderungsentscheid.Kenntnis);
            dienste.Verlauf.SpeichereProtokoll(new Verlaufseintrag(Guid.NewGuid(), null, daten.Anlage.Id,
                Verlaufsart.Kontrollbericht, daten.Erstellt, $"{daten.Ergebnis}. " + geaendert switch
                {
                    0 => "Keine Einstellung geändert.",
                    1 => "1 Einstellung geändert.",
                    _ => $"{geaendert} Einstellungen geändert.",
                }, name), pdf);
            // Was der Installateur am Display zurückstellt, gilt für das nächste Mal mit dem früheren Wert. Stellt er
            // es doch nicht zurück, fällt es bei der nächsten Kontrolle wieder als Änderung auf.
            var werte = new Dictionary<string, string>(stand.Werte, StringComparer.Ordinal);
            foreach (var a in Aenderungen.Where(a => a.Entscheid == Aenderungsentscheid.Zurueckgestellt))
            {
                werte[a.SollwertId] = _frueher[a.SollwertId];
            }

            if (_geraet is { } geraet)
            {
                Firmwarevergleich.Merke(dienste, daten.Anlage, geraet);
            }

            dienste.Kontrollen.Merke(new Kontrolle(Guid.NewGuid(), daten.Anlage.Id, daten.Erstellt,
                (stand with { Werte = werte }).Schreibe()));
            if (daten.NaechsteKontrolle is { } tag && KundeId is { } kunde)
            {
                // Nach einer Korrektur am selben Tag soll die Erinnerung nicht doppelt dastehen.
                var text = $"{daten.Anlage.Name}: Jahreskontrolle";
                if (!dienste.Erinnerungen.Kunde(kunde).Any(e => e.Erledigt is null && e.Faellig == tag && e.Text == text))
                {
                    dienste.Erinnerungen.Merke(kunde, tag, text);
                }
            }
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e) || e is AnlageUnbekannt or KundeUnbekannt)
        {
            Fehler = $"Das PDF ist gespeichert, die Kontrolle steht aber nicht vollständig in der App: {e.Message}";
            return;
        }

        Leere();
        Bemerkung = "";
        Ergebnis = _vorschlag = Ergebnisse[0];
        LetzteKontrolle = LiesLetzte();
        Abgeschlossen = $"Die Kontrolle ist abgeschlossen. Der Bericht liegt unter {ziel} und im Verlauf.";
    }

    private KontrollDaten BaueBericht()
    {
        var dienste = _haupt.Dienste;
        var anlage = _anlage.Gespeichert;
        var e = anlage.Eckdaten;
        IEnumerable<Kontrollaenderung> firmware = Firmware is null ? []
            : [new Kontrollaenderung("Firmware", "", Firmware, Aenderungsentscheid.Kenntnis)];
        var gelesen = _geraet is { } geraet ? Firmwarevergleich.Stand(anlage, geraet, dienste.Jetzt) : null;
        return new KontrollDaten(
            Firmwarevergleich.FuerBericht(anlage, gelesen ?? dienste.Firmware.Staende().GetValueOrDefault(anlage.Id)),
            dienste.Modul.Modelle.FirstOrDefault(m => m.Id == e.ModellId),
            dienste.Modul.Batterien.FirstOrDefault(b => b.Id == e.BatterieId), dienste.Jetzt,
            Vergleichstext[(Vergleichstext.IndexOf(". ", StringComparison.Ordinal) + 2)..], Ergebnis.Name, Bemerkung,
            [.. Aenderungen.Select(a => new Kontrollaenderung($"{a.Seite}, {a.Name}", a.Frueher, a.Heute, a.Entscheid)),
                .. firmware],
            [.. Zeilen.Select(z => new Kontrollzeile(z.Ort, z.Frueher, z.Heute, z.Ergebnis))],
            Meldungstitel, [.. Meldungen.Select(m => $"{m.Code} {m.Text}")],
            [
                new Berichtsgruppe("Batterie", [.. Batterie.Select(z => new Berichtszeile(z.Name, z.Wert))]),
                new Berichtsgruppe("Gerät",
                    [.. Geraet.Select(z => new Berichtszeile(z.Name, z.Wert)), new Berichtszeile("Uhr des Geräts", Uhrvergleich)]),
            ],
            Zaehler, [.. Punkte.Select(p => new Kontrollpunkt(p.Text, p.Abgehakt))],
            Erinnern && KannErinnern ? NaechsteKontrolle : null)
        {
            Demo = dienste.IstDemo,
            Firma = dienste.Firma.Lies(),
            Kunde = KundeId is { } kunde ? dienste.Kunden.Alle().FirstOrDefault(k => k.Id == kunde)?.Name : null,
            Namensform = dienste.IstDemo ? Dateinamenform.Art : dienste.Laptop.Lies().Namensform,
        };
    }
}
