using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeSchreiben;
using WrAssistent.Kern;
using WrAssistent.Verbindung;

namespace WrAssistent.App.Schreiben;

/// <summary>
/// Schreibt einzelne Sollwerte auf das Gerät, jeden nach einer eigenen Rückfrage. Was erlaubt ist, entscheidet der
/// <see cref="Schreibplan"/>, gesendet wird nur über den <see cref="Schreibablauf"/>.
/// </summary>
public sealed partial class SchreibenModell : ObservableObject, IDisposable, IUngespeichert
{
    private const string Betriebsstrom = "netzladung.strom.betrieb";
    private const string Inbetriebnahme = "netzladung.strom.inbetriebnahme";
    private const string Wartet = "Eine Änderung am Wechselrichter läuft noch";
    private const string NochNichts =
        "Die Änderung ist noch nicht gesendet. Gehst du jetzt weg, bricht die App sie ab und schreibt nichts.";
    private const string Gesendet =
        "Die App ändert gerade eine Einstellung am Wechselrichter. Warte auf das Ergebnis, sonst bleibt es vielleicht unbekannt.";

    private readonly HauptModell _haupt;
    private readonly AnlageModell _anlage;
    private readonly Geraetezugang _zugang;
    private readonly Schreibkarte _karte;
    private readonly Schreibplan _plan;
    private readonly CancellationTokenSource _ende = new();
    private Auslesung? _auslesung;
    private bool _backupErledigt;
    private Vorgang? _eigener;

    public SchreibenModell(HauptModell haupt, AnlageModell anlage, Geraetezugang zugang)
        : this(haupt, anlage, zugang, Schreibkarte.Eingebettet)
    {
    }

    internal SchreibenModell(HauptModell haupt, AnlageModell anlage, Geraetezugang zugang, Schreibkarte karte)
    {
        _karte = karte;
        _haupt = haupt;
        _anlage = anlage;
        _zugang = zugang;
        _plan = new Schreibplan(_karte, haupt.Dienste.Modul.Modelle, haupt.Dienste.Modul.Batterien,
            Anwendung.KannSchreiben);
        BrauchtVerbindung = haupt.Dienste.Anlagen.Verbindungsangaben(anlage.Id)?.Ip is null;
        LiesVerlauf();
        haupt.PropertyChanged += VorgangGeaendert;
        FolgeVorgang();
    }

    /// <summary>Die laufende oder letzte Änderung.</summary>
    public Task Lauf { get; private set; } = Task.CompletedTask;

    /// <summary>Für diese Anlage ist noch kein Gerät bekannt.</summary>
    public bool BrauchtVerbindung { get; }

    /// <summary>Eine frühere Änderung hat kein Ergebnis, und keine spätere hat geklärt, was gilt.</summary>
    [ObservableProperty]
    public partial string? Unterbrochen { get; private set; }

    public string? Ungespeichert => _eigener?.Warnung;

    /// <summary>Was gerade läuft, null in Ruhe.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Laeuft), nameof(ZeigtAnfang))]
    [NotifyCanExecuteChangedFor(nameof(AuslesenCommand))]
    public partial string? Taetigkeit { get; private set; }

    public bool Laeuft => Taetigkeit is not null;

    public bool ZeigtAnfang => !Laeuft && !HatZeilen && Hilfe is null && !BrauchtVerbindung;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAnfang))]
    public partial string? Hilfe { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatGeraet))]
    public partial string? Geraetename { get; private set; }

    public bool HatGeraet => Geraetename is not null;

    [ObservableProperty]
    public partial string Geraetezusatz { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatZeilen), nameof(ZeigtAnfang))]
    public partial IReadOnlyList<Schreibzeile> Zeilen { get; private set; } = [];

    public bool HatZeilen => Zeilen.Count > 0;

    /// <summary>Gilt für das ganze Gerät, etwa eine fremde Seriennummer.</summary>
    [ObservableProperty]
    public partial string? GemeinsamerGrund { get; private set; }

    /// <summary>Was das Gerät beim Auslesen nicht lieferte, null wenn alles da ist.</summary>
    [ObservableProperty]
    public partial string? Unvollstaendig { get; private set; }

    /// <summary>Was die letzte Änderung ergab.</summary>
    [ObservableProperty]
    public partial string? Ergebnis { get; private set; }

    [ObservableProperty]
    public partial bool ErgebnisIstGut { get; private set; }

    /// <summary>Die gezeigten Werte sind nicht mehr sicher. Bis zum nächsten Auslesen schreibt die App nichts.</summary>
    [ObservableProperty]
    public partial bool MussNeuAuslesen { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatVerlauf))]
    public partial IReadOnlyList<Aenderungszeile> Verlauf { get; private set; } = [];

    public bool HatVerlauf => Verlauf.Count > 0;

    private bool Bereit => !Laeuft && !MussNeuAuslesen && Unvollstaendig is null && _haupt.Vorgang is null && TestErlaubt;

    private bool KannAuslesen => !Laeuft && !BrauchtVerbindung;

    // Bricht nur ab, was noch nicht gesendet ist. Eine laufende Änderung führt der Schreibablauf zu Ende.
    public void Dispose()
    {
        _haupt.PropertyChanged -= VorgangGeaendert;
        _ende.Cancel();
    }

    private void VorgangGeaendert(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HauptModell.Vorgang))
        {
            FolgeVorgang();
        }
    }

    // Schreibt noch eine schon verlassene Seite, wartet diese hier: Zwei Änderungen zugleich könnten zusammen
    // ergeben, was jede einzeln nicht darf.
    private void FolgeVorgang()
    {
        if (_eigener is not null)
        {
            return;
        }

        var wartete = Taetigkeit == Wartet;
        if (_haupt.Vorgang is not null)
        {
            Taetigkeit = Wartet;
        }
        else if (wartete)
        {
            Taetigkeit = null;
            LiesVerlauf();
        }
    }

    partial void OnTaetigkeitChanged(string? value) => MeldeKnoepfe();

    partial void OnMussNeuAuslesenChanged(bool value) => MeldeKnoepfe();

    private void MeldeKnoepfe()
    {
        foreach (var zeile in Zeilen)
        {
            zeile.Schreibe.NotifyCanExecuteChanged();
        }

        foreach (var zeile in Verlauf)
        {
            zeile.Zurueck?.NotifyCanExecuteChanged();
        }

        BeginneTestCommand.NotifyCanExecuteChanged();
        DisplayStimmtCommand.NotifyCanExecuteChanged();
        DisplayStimmtNichtCommand.NotifyCanExecuteChanged();
        VergleicheCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ZumAuslesen() => _haupt.OeffneReiter(ReiterId.Auslesen);

    [RelayCommand(CanExecute = nameof(KannAuslesen))]
    private async Task Auslesen()
    {
        Taetigkeit = "Verbindet und liest die Einstellungen";
        Ergebnis = null;
        Leere();
        try
        {
            await using var sitzung = await VerbindeAsync();
            if (sitzung is not null)
            {
                Zeige(await sitzung.LiesAsync(_ende.Token));
                MussNeuAuslesen = false;
            }
        }
        catch (OperationCanceledException)
        {
            // Seite verlassen.
        }
        catch (Exception e) when (e is VerbindungsFehler or SocketException || HauptModell.IstSpeicherfehler(e))
        {
            Leere();
            Hilfe = e.Message;
        }
        finally
        {
            Taetigkeit = null;
        }
    }

    private void Leere()
    {
        _auslesung = null;
        Hilfe = null;
        Geraetename = null;
        Geraetezusatz = "";
        GemeinsamerGrund = null;
        Unvollstaendig = null;
        Zeilen = [];
        LiesVerlauf();
    }

    // Null, wenn kein Gerät antwortet. Dann steht der Grund in Hilfe.
    private async Task<Sitzung?> VerbindeAsync()
    {
        var angaben = _haupt.Dienste.Anlagen.Verbindungsangaben(_anlage.Id)!;
        var versuch = await _zugang.VerbindeAsync(null, angaben, _ende.Token);
        if (versuch.Sitzung is null)
        {
            Hilfe = versuch.Hilfe?.Meldung ?? "Das Gerät antwortet nicht.";
        }

        return versuch.Sitzung;
    }

    private Anlagenbezug Bezug => new(_anlage.Gespeichert.Eckdaten.ModellId, _anlage.Gespeichert.Seriennummer,
        _anlage.Gespeichert.Eckdaten.BatterieId, _anlage.Gespeichert.Batterietyp, _anlage.Gespeichert.Eckdaten.Module);

    private void Zeige(Auslesung auslesung)
    {
        _auslesung = auslesung;
        var geraet = auslesung.Geraet;
        Geraetename = _haupt.Dienste.Modul.Modelle.FirstOrDefault(m => m.Id == geraet.ModellId)?.Name
            ?? "Unbekanntes Gerät";
        Geraetezusatz = geraet.Seriennummer.Length > 0 ? $"Seriennummer {geraet.Seriennummer}" : "";

        Unvollstaendig = auslesung.Fehler.Count > 0 ? string.Join(" ", auslesung.Fehler) : null;

        LiesTest(_haupt.Dienste.Aenderungen.Alle(_anlage.Id));
        var orte = Menueorte.Lies(_anlage.Schritte);
        var ziele = Ziele();
        var posten = _plan.Erstelle(auslesung, Bezug, [.. ziele.Values]).ToDictionary(p => p.Ziel.SollwertId);
        var gruende = posten.Values.Select(p => p.Grund).Distinct().ToList();
        GemeinsamerGrund = gruende is [{ Length: > 0 } einziger] && posten.Count > 1 ? einziger : null;
        Zeilen = [.. orte.Where(o => _karte.Register.Any(e => e.Id == o.Key)).Select(o => Baue(o.Key, o.Value))];
        LiesVerlauf();

        Schreibzeile Baue(string id, Menueort ort)
        {
            var eintrag = _karte.Register.First(e => e.Id == id);
            var stelle = $"{ort.Menue}, {ort.Seite}";
            if (!posten.TryGetValue(id, out var p))
            {
                var roh = Enumerable.Range(eintrag.Start, eintrag.Anzahl)
                    .Where(r => auslesung.Register.ContainsKey((ushort)r)).Select(r => auslesung.Register[(ushort)r]).ToList();
                return new Schreibzeile(id, ort.Feld, stelle, roh.Count == eintrag.Anzahl ? eintrag.Text(roh) : "–", "offen", "",
                    GemeinsamerGrund is null
                        ? "Der Sollwert ist noch offen. Schreiben geht erst mit deiner Eingabe in der Einrichtung."
                        : "", false, false, Nie) { Teststand = Zeilenstand(id) };
            }

            var schreibbar = p.Stand == Postenstand.Schreibbar;
            var neu = p.Nachher.Count > 0 ? eintrag.Text(p.Nachher) : Anzeige.Wert(p.Ziel.Wert, eintrag.Einheit);
            return new Schreibzeile(id, ort.Feld, stelle, p.Vorher.Count > 0 ? eintrag.Text(p.Vorher) : "–", neu,
                p.Ziel.Status == RegelStatus.Offen
                    ? $"offen, vom Installateur {p.Ziel.Quelle.Stelle}" : Anzeige.Quelle(p.Ziel.Quelle),
                GemeinsamerGrund is null ? p.Grund : "", p.Stand == Postenstand.SchonRichtig, schreibbar,
                schreibbar ? new RelayCommand(() => Frage(p, ort, null), () => Bereit) : Nie) { Teststand = Zeilenstand(id) };
        }
    }

    // Nicht statisch: Ein gemeinsamer Befehl hielte die Knöpfe aller früheren Seiten fest.
    private RelayCommand Nie { get; } = new(() => { }, () => false);

    // Bestätigte Sollwerte, bei offenen die Eingabe des Installateurs für genau diese Kombination.
    private Dictionary<string, Zielwert> Ziele()
    {
        var eckdaten = _anlage.Gespeichert.Eckdaten;
        var satz = Auswahl.Berechne(_haupt.Dienste.Modul, eckdaten);
        var eingaben = Vorgabewerte.Lies(_haupt.Dienste, eckdaten, satz);
        var betriebHatFeld = _anlage.Schritte.Any(s => s.Felder.Any(f => f.SollwertId == Betriebsstrom));
        var ziele = new Dictionary<string, Zielwert>(StringComparer.Ordinal);
        foreach (var soll in satz.Werte.Where(w => _karte.Register.Any(e => e.Id == w.Id)))
        {
            if (soll is { Wert: { } wert, Status: RegelStatus.Bestaetigt })
            {
                ziele[soll.Id] = new Zielwert(soll.Id, wert, soll.Status, soll.Quelle);
            }
            else if ((eingaben.GetValueOrDefault(soll.Id) ?? (soll.Id == Betriebsstrom && !betriebHatFeld
                         ? eingaben.GetValueOrDefault(Inbetriebnahme) : null)) is { } eingabe)
            {
                ziele[soll.Id] = new Zielwert(soll.Id, eingabe.Wert, RegelStatus.Offen, new Quelle("Installateur",
                    $"am {eingabe.Zeit.ToLocalTime().ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}"));
            }
        }

        return ziele;
    }

    private void Frage(Schreibposten posten, Menueort ort, Guid? machtRueckgaengig)
    {
        var eintrag = _karte.Register.First(e => e.Id == posten.Ziel.SollwertId);
        // «A» allein sagt nichts.
        var feld = ort.Feld.Length < 3 ? $"{ort.Seite}, {ort.Feld}" : ort.Feld;
        var gefragt = false;
        _haupt.Frage($"{feld} von {eintrag.Text(posten.Vorher)} auf {eintrag.Text(posten.Nachher)} ändern?",
            string.Join(" ", new[]
            {
                $"Am Gerät steht das Feld unter {ort.Menue}, {ort.Seite}.",
                machtRueckgaengig is not null ? "Das ist der Wert von vor der Änderung."
                    : posten.Ziel.Status == RegelStatus.Offen
                        ? $"Der neue Wert ist eine Eingabe {posten.Ziel.Quelle.Stelle} für diese Kombination aus Modell, Batterie und Modulzahl. Er stammt nicht aus den Regeln." : "",
                posten.Grenze.Length > 0 ? $"Erlaubt sind {posten.Grenze}." : "",
                posten.Ziel.SollwertId == "wochentage" && ((posten.Vorher[0] ^ posten.Nachher[0]) & 1) != 0 ? "Das Register enthält auch den Schalter «Time of use», er ändert sich mit." : "",
                Rohwerte.Text(posten.Start, ("jetzt", posten.Vorher), ("neu", posten.Nachher)),
                "Die App schreibt nur diesen einen Wert und liest ihn danach zurück.",
            }.Where(t => t.Length > 0)),
            "Schreiben", () =>
            {
                if (!gefragt && Bereit)
                {
                    gefragt = true;
                    Starte(posten, ort, machtRueckgaengig);
                }
            });
    }

    private void Starte(Schreibposten posten, Menueort ort, Guid? machtRueckgaengig) =>
        Lauf = Fuehre(posten, ort, machtRueckgaengig);

    private async Task Fuehre(Schreibposten posten, Menueort ort, Guid? machtRueckgaengig)
    {
        var vorgang = _eigener = new Vorgang(NochNichts);
        _haupt.Vorgang = vorgang;
        Ergebnis = null;
        Hilfe = null;
        Taetigkeit = "Erstellt zuerst ein Backup";
        try
        {
            var grund = _backupErledigt ? null : await Sichere();
            _ende.Token.ThrowIfCancellationRequested();
            if (grund is not null)
            {
                _haupt.Frage("Ohne Backup schreiben?",
                    $"{grund} Die Werte des Geräts vor der Änderung speichert die App trotzdem, aber nur auf diesem Laptop.",
                    "Ohne Backup schreiben", () =>
                    {
                        if (Bereit)
                        {
                            _backupErledigt = true;
                            Starte(posten, ort, machtRueckgaengig);
                        }
                    });
                return;
            }

            _backupErledigt = true;
            Taetigkeit = $"Schreibt {ort.Feld} und liest zurück";
            await Schreibe(posten, ort, machtRueckgaengig, vorgang);
        }
        catch (OperationCanceledException)
        {
            // Seite verlassen, bevor etwas gesendet war.
            Melde($"{ort.Seite}, {ort.Feld}: Es wurde nichts geschrieben, weil du die Seite vorher verlassen hast.", gut: false);
        }
        // Der Ablauf wirft nur, solange nichts gesendet ist. Die eine andere Ausnahme fängt Schreibe selbst.
        catch (Exception e)
        {
            // Steht schon ein Ergebnis da, scheiterte erst das Trennen.
            if (Ergebnis is null)
            {
                Melde($"Es wurde nichts geschrieben. {e.Message}", gut: false);
            }

            MussNeuAuslesen = true;
        }
        finally
        {
            // Zuerst freigeben, sonst bleiben die Knöpfe dieser Seite gesperrt.
            _haupt.Vorgang = null;
            _eigener = null;
            Taetigkeit = null;
        }
    }

    private async Task Schreibe(Schreibposten posten, Menueort ort, Guid? machtRueckgaengig, Vorgang vorgang)
    {
        await using var sitzung = await VerbindeAsync();
        if (sitzung is null)
        {
            throw new SchreibenAbgebrochen(Hilfe!);
        }

        var eintrag = _karte.Register.First(e => e.Id == posten.Ziel.SollwertId);
        var ablauf = new Schreibablauf(sitzung, _plan,
            new Aenderungsablage(_haupt.Dienste, _anlage.Id, $"{ort.Seite}, {ort.Feld}", eintrag, id =>
                (vorgang.Eintrag, vorgang.Warnung) = (id, Gesendet)), _haupt.Dienste.Uhr);
        Schreibergebnis ergebnis;
        var zusatz = "";
        try
        {
            ergebnis = await ablauf.FuehreAusAsync(posten, Bezug, _ende.Token, machtRueckgaengig);
        }
        catch (ErgebnisNichtGespeichert e)
        {
            ergebnis = e.Ergebnis;
            zusatz = $" Das Ergebnis liess sich nicht speichern: {e.InnerException!.Message}";
        }
        finally
        {
            vorgang.Eintrag = null;
        }

        MerkeIstwert(posten, ergebnis, eintrag);
        Melde($"{ort.Seite}, {ort.Feld}: " + Text(ergebnis, eintrag, posten) + zusatz,
            ergebnis.Ausgang == Ausgang.Bestaetigt && zusatz.Length == 0);
        MussNeuAuslesen = ergebnis.Ausgang is Ausgang.NichtUebernommen or Ausgang.Ungewiss || zusatz.Length > 0;
        try
        {
            LiesVerlauf();
            if (!MussNeuAuslesen && !_ende.IsCancellationRequested)
            {
                Zeige(await sitzung.LiesAsync(_ende.Token));
            }
        }
        // Das Ergebnis steht schon da. Ohne frische Werte schreibt die App nicht weiter.
        catch (Exception)
        {
            MussNeuAuslesen = true;
        }
    }

    private static string Text(Schreibergebnis e, Schreibeintrag eintrag, Schreibposten posten) => (e.Ausgang switch
    {
        Ausgang.Bestaetigt => $"Geschrieben und zurückgelesen, jetzt {eintrag.Text(posten.Nachher)}. {e.Hinweis}",
        Ausgang.NichtUebernommen when e.Gelesen is null => e.Hinweis,
        Ausgang.NichtUebernommen =>
            $"Nicht übernommen, das Gerät meldet {eintrag.Text(e.Gelesen)}. Bitte am Display prüfen. {e.Hinweis}",
        Ausgang.Abgelehnt => $"Nichts geändert. {e.Hinweis}",
        _ => $"Ergebnis unbekannt. Bitte neu auslesen oder am Display prüfen. {e.Hinweis}",
    }).TrimEnd() + " " + Rohwerte.Text(posten.Start, ("vorher", posten.Vorher), ("neu", posten.Nachher), ("gelesen", e.Gelesen));

    // Ist die Seite schon verlassen, steht das Ergebnis oben im Rahmen.
    private void Melde(string text, bool gut)
    {
        (Ergebnis, ErgebnisIstGut) = (text, gut);
        if (!_ende.IsCancellationRequested)
        {
            return;
        }

        if (gut)
        {
            _haupt.MeldeErfolg(text);
        }
        else
        {
            _haupt.Meldung = text;
        }
    }

    // Was zurückgelesen ist, gilt als neuer Istwert. Ist das Ergebnis unbekannt, gilt auch der alte nicht mehr.
    private void MerkeIstwert(Schreibposten posten, Schreibergebnis ergebnis, Schreibeintrag eintrag)
    {
        if (ergebnis.Ausgang == Ausgang.Abgelehnt || (ergebnis.Ausgang == Ausgang.NichtUebernommen && ergebnis.Gelesen is null))
        {
            return;
        }

        var id = posten.Ziel.SollwertId;
        var wert = ergebnis.Gelesen is { } g ? eintrag.Regelwert(g) : null;
        var dienste = _haupt.Dienste;
        try
        {
            var bisher = dienste.Anlagen.Istwerte(_anlage.Id).FirstOrDefault(i => i.SollwertId == id);
            if (bisher is not null && wert is not null && Werteingabe.Gleich(bisher.Wert, wert))
            {
                return;
            }

            if (Ziele().GetValueOrDefault(id)?.Wert != wert)
            {
                _anlage.OeffneSchritte([id]);
            }

            dienste.Entscheide.SetzeZurueck(_anlage.Id, id);
            if (wert is null)
            {
                dienste.Anlagen.LoescheIstwert(_anlage.Id, id);
            }
            else
            {
                dienste.Anlagen.SpeichereIstwert(new Istwert(_anlage.Id, id, wert, dienste.Jetzt, Herkunft.Ausgelesen));
            }

            _anlage.Aktualisiere();
        }
        // Am Gerät ist schon alles geschehen. Das Ergebnis muss trotzdem erscheinen.
        catch (Exception e)
        {
            _haupt.Meldung = $"Der ausgelesene Wert ist nicht gespeichert: {e.Message}";
        }
    }

    // Null, wenn ein frisches Backup da ist.
    private async Task<string?> Sichere()
    {
        var backup = _haupt.Backup;
        if (!backup.IstEingerichtet)
        {
            return "Es ist noch kein Backup eingerichtet.";
        }

        await backup.Sichere();
        return backup.Stand.Fehler is { } fehler ? $"Das Backup ist gescheitert: {fehler}" : null;
    }

    // Zurück geht nur die letzte Änderung einer Einstellung, und nur mit frischen Werten vom Gerät.
    private void LiesVerlauf()
    {
        var orte = Menueorte.Lies(_anlage.Schritte);
        var gesehen = new HashSet<string>(StringComparer.Ordinal);
        var laufend = _haupt.Vorgang?.Eintrag;
        var alle = _haupt.Dienste.Aenderungen.Alle(_anlage.Id);
        Verlauf = [.. alle.Select(a =>
            Aenderungszeile.Aus(a, gesehen.Add(a.SollwertId) ? Zurueck(a) : null, a.Id == laufend))];
        Unterbrochen = alle.Any(a => a.Stand == Schreibstand.Begonnen && a.Id != laufend && a.IstUngeklaert(alle))
            ? "Eine frühere Änderung wurde unterbrochen, ihr Ergebnis ist nicht gespeichert. Lies das Gerät aus und prüfe den Wert am Display."
            : null;
        LiesTest(alle);

        RelayCommand? Zurueck(Aenderung a)
        {
            if (_auslesung is null || !orte.TryGetValue(a.SollwertId, out var ort))
            {
                return null;
            }

            // Nach einem Gerätetausch gehört der alte Wert zu einem anderen Gerät.
            if (_haupt.Dienste.Aenderungen.Stand(a.GeraetestandId)?.Seriennummer != _auslesung.Geraet.Seriennummer)
            {
                return null;
            }

            var posten = _plan.Rueckweg(_auslesung, Bezug, a.SollwertId, a.Vorher);
            return posten.Stand == Postenstand.Schreibbar
                ? new RelayCommand(() => Frage(posten, ort, a.Id), () => Bereit)
                : null;
        }
    }
}
