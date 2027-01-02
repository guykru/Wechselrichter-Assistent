using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;
using WrAssistent.Verbindung;
using Verbindungsart = WrAssistent.DeyeLesen.Verbindungsart;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Eintrag einer Auswahlliste. Ohne Id entscheidet die App.</summary>
public sealed record Listenwahl(string? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Ein Gerät aus der Suche, wenn mehrere in Frage kommen.</summary>
public sealed record Treffer(string Name, string Zusatz, IAsyncRelayCommand Waehle);

/// <summary>Ein Rat nach einem Fehler, mit dem Weg zum passenden Feld.</summary>
public sealed record Tippzeile(string Text, bool HatFeld, IRelayCommand Eingeben);

/// <summary>
/// Findet das Gerät im Netz, liest seine Einstellungen und vergleicht sie mit den Sollwerten. Gespeichert
/// wird erst, wenn der Installateur die Werte am Display verglichen hat. Auf das Gerät schreibt hier nichts.
/// </summary>
public sealed partial class AuslesenModell : ObservableObject, IDisposable
{
    private const string Berichtshinweis = "Alle gelesenen Werte als Textdatei, ohne IP-Adresse und Seriennummern.";

    // Mit Testberichten werden Register bestätigt. Einer aus der Demo darf dafür nie durchgehen.
    private const string Demohinweis = "DEMO: Dieses Gerät ist simuliert, alle Werte sind erfunden.\n\n";
    private const string Inbetriebnahme = "netzladung.strom.inbetriebnahme";

    private readonly HauptModell _haupt;
    private readonly AnlageModell _anlage;
    private readonly Geraetezugang _zugang;
    private readonly CancellationTokenSource _ende = new();
    private CancellationTokenSource? _lauf;
    private Auslesung? _auslesung;

    public AuslesenModell(HauptModell haupt, AnlageModell anlage, Geraetezugang zugang)
    {
        _haupt = haupt;
        _anlage = anlage;
        _zugang = zugang;
        Modelle = [new(null, "automatisch"), .. haupt.Dienste.Modul.Modelle.Select(m => new Listenwahl(m.Id, m.Name))];

        var bekannt = haupt.Dienste.Anlagen.Verbindungsangaben(anlage.Id) ?? new Verbindungsangaben();
        IpText = bekannt.Ip?.ToString() ?? "";
        SerieText = bekannt.LoggerSerie?.ToString(CultureInfo.InvariantCulture) ?? "";
        AdresseText = bekannt.ModbusAdresse.ToString(CultureInfo.InvariantCulture);
        ArtWahl = Arten.First(a => a.Id == bekannt.Art.ToString());
        FirmwareText = bekannt.LoggerFirmware ?? "";
        ModellWahl = Modelle.FirstOrDefault(m => m.Id == bekannt.ModellId) ?? Modelle[0];
    }

    /// <summary>Die Ansicht soll dieses Feld zeigen und den Fokus darauf setzen.</summary>
    public event Action<Angabe>? FeldGewuenscht;

    // Angaben zur Verbindung

    [ObservableProperty]
    public partial bool FormularOffen { get; set; }

    [ObservableProperty]
    public partial string IpText { get; set; }

    [ObservableProperty]
    public partial string SerieText { get; set; }

    [ObservableProperty]
    public partial string AdresseText { get; set; }

    [ObservableProperty]
    public partial Listenwahl ArtWahl { get; set; }

    [ObservableProperty]
    public partial string FirmwareText { get; set; }

    [ObservableProperty]
    public partial Listenwahl ModellWahl { get; set; }

    [ObservableProperty]
    public partial string? IpFehler { get; private set; }

    [ObservableProperty]
    public partial string? SerieFehler { get; private set; }

    [ObservableProperty]
    public partial string? AdresseFehler { get; private set; }

    public IReadOnlyList<Listenwahl> Arten { get; } =
    [
        new(nameof(Verbindungsart.Automatisch), "automatisch"),
        new(nameof(Verbindungsart.ModbusTcp), "Modbus TCP, Port 502"),
        new(nameof(Verbindungsart.Solarman), "Solarman, Port 8899"),
    ];

    public IReadOnlyList<Listenwahl> Modelle { get; }

    // Ablauf

    /// <summary>Was gerade läuft, null in Ruhe.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Laeuft), nameof(ZeigtAnfang))]
    [NotifyCanExecuteChangedFor(nameof(SucheCommand), nameof(VerbindeCommand), nameof(UebernehmenCommand))]
    public partial string? Taetigkeit { get; private set; }

    public bool Laeuft => Taetigkeit is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAnfang))]
    public partial Hilfe? Hilfe { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<Tippzeile> Tipps { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatTreffer), nameof(ZeigtAnfang))]
    public partial IReadOnlyList<Treffer> Treffer { get; private set; } = [];

    public bool HatTreffer => Treffer.Count > 0;

    /// <summary>Noch nichts gesucht und nichts gelesen.</summary>
    public bool ZeigtAnfang => !Laeuft && Hilfe is null && !HatTreffer && Geraetename is null;

    // Ergebnis

    /// <summary>Null, solange kein bekanntes Gerät gelesen ist.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAnfang), nameof(HatGeraet))]
    public partial string? Geraetename { get; private set; }

    public bool HatGeraet => Geraetename is not null;

    /// <summary>Das Gerät meldet eine andere Seriennummer als die Anlage. Bis das geklärt ist, wird nichts übernommen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FalschesGeraet))]
    [NotifyCanExecuteChangedFor(nameof(UebernehmenCommand), nameof(EckdatenAnpassenCommand))]
    public partial string? Seriennummerwarnung { get; private set; }

    public bool FalschesGeraet => Seriennummerwarnung is not null;

    [ObservableProperty]
    public partial string Geraetezusatz { get; private set; } = "";

    /// <summary>Eckdaten nennen ein anderes Modell oder sind unvollständig. Dann gibt es keinen Vergleich.</summary>
    [ObservableProperty]
    public partial string? Modellkonflikt { get; private set; }

    /// <summary>Das ausgelesene Modell lässt sich mit einem Klick in die Eckdaten übernehmen.</summary>
    [ObservableProperty]
    public partial bool KannAnpassen { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatZeilen))]
    [NotifyCanExecuteChangedFor(nameof(UebernehmenCommand))]
    public partial IReadOnlyList<Lesezeile> Zeilen { get; private set; } = [];

    public bool HatZeilen => Zeilen.Count > 0;

    [ObservableProperty]
    public partial string Zusammenfassung { get; private set; } = "";

    /// <summary>Felder, für die es keine gesicherte Quelle zum Auslesen gibt.</summary>
    [ObservableProperty]
    public partial string VonHand { get; private set; } = "";

    /// <summary>Der Installateur hat die Werte am Display verglichen.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UebernehmenCommand))]
    public partial bool Verglichen { get; set; }

    [ObservableProperty]
    public partial string? Uebernommen { get; private set; }

    /// <summary>Ohne Seriennummern und IP-Adresse, zum Weitergeben. Null, solange nichts gelesen ist.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatTestbericht))]
    public partial string? Testbericht { get; private set; }

    public bool HatTestbericht => Testbericht is not null;

    public string TestberichtName => $"Testbericht {_haupt.Dienste.Jetzt:yyyy-MM-dd HHmm}.txt";

    public bool KannZurPruefung => _haupt.Reiter.Any(r => r.Id == ReiterId.Pruefung);

    public void Dispose() => _ende.Cancel();

    [RelayCommand(CanExecute = nameof(InRuhe))]
    private Task Suche() => Fuehre("Sucht Wechselrichter im Netz", async ct =>
    {
        // Gesucht wird frisch. Eine alte Adresse soll die Suche nicht einengen.
        if (LiesFormular() is not { } angaben)
        {
            return;
        }

        Merke(angaben);
        var ohneIp = angaben with { Ip = null };
        var funde = await _zugang.SucheAsync(ct);
        if (funde.Count == 0)
        {
            ZeigeHilfe(Verbindungshilfe.Rate(null, ohneIp));
        }
        else if (funde.Count == 1)
        {
            await Lies(funde[0], ohneIp, ct);
        }
        else
        {
            await Waehle(funde, ohneIp, ct);
        }
    });

    [RelayCommand(CanExecute = nameof(InRuhe))]
    private Task Verbinde() => Fuehre("Verbindet mit dem Gerät", async ct =>
    {
        if (LiesFormular() is not { } angaben)
        {
            return;
        }

        if (angaben.Ip is null)
        {
            IpFehler = "Bitte die IP-Adresse des Loggers eingeben oder zuerst suchen.";
            return;
        }

        await Lies(null, angaben, ct);
    });

    private bool InRuhe => !Laeuft;

    [RelayCommand]
    private void Abbrechen() => _lauf?.Cancel();

    [RelayCommand(CanExecute = nameof(GehoertZurAnlage))]
    private void EckdatenAnpassen()
    {
        if (_auslesung?.Geraet.ModellId is { } id)
        {
            _anlage.Modelle.First(w => w.Id == id).Gewaehlt = true;
            Verglichen = false;
            ZeigeWerte();
            MeldeSpeicherfehler();
        }
    }

    private bool GehoertZurAnlage => !FalschesGeraet;

    /// <summary>Die Nummer bei der Anlage war falsch abgeschrieben, das Gerät ist das richtige.</summary>
    [RelayCommand]
    private void SeriennummerBerichtigen() => BestaetigeGeraet(ersetzt: false);

    /// <summary>Hier steht jetzt ein anderes Gerät. Auch die Firmware bei der Anlage gehört zum alten.</summary>
    [RelayCommand]
    private void GeraetErsetzt() => BestaetigeGeraet(ersetzt: true);

    private void BestaetigeGeraet(bool ersetzt)
    {
        if (_auslesung?.Geraet is not { } geraet)
        {
            return;
        }

        var bisher = (_anlage.Seriennummer, _anlage.Firmware);
        _anlage.Seriennummer = geraet.Seriennummer;
        if (ersetzt)
        {
            _anlage.Firmware = geraet.Firmware;
        }

        _anlage.UebernimmEingaben();
        MeldeSpeicherfehler();
        if (Seriennummern.Warnung(_anlage.Gespeichert.Seriennummer, geraet.Seriennummer) is null)
        {
            Seriennummerwarnung = null;
        }
        else
        {
            // Nicht gespeichert: Es bleibt gesperrt, auch beim nächsten Auslesen.
            (_anlage.Seriennummer, _anlage.Firmware) = bisher;
        }
    }

    // Der Fehler selbst steht nur auf der Seite «Anlage».
    private void MeldeSpeicherfehler()
    {
        if (_anlage.Speicherfehler is { } fehler)
        {
            _haupt.Meldung = $"Die Anlage: {fehler}";
        }
    }

    [RelayCommand(CanExecute = nameof(KannUebernehmen))]
    private void Uebernehmen()
    {
        var gewaehlt = Zeilen.Where(z => z is { Uebernehmen: true, Wert: not null }).ToList();
        var unklar = Zeilen.Where(z => z.Unklar).ToList();
        IReadOnlyList<Lesezeile> alt;
        IReadOnlyList<Schritt> geoeffnet;
        Uebernommen = null;
        try
        {
            var bisher = _haupt.Dienste.Anlagen.Istwerte(_anlage.Id).ToDictionary(i => i.SollwertId);
            alt = [.. Zeilen.Where(z => z.Zustand == Lesezustand.NichtGelesen && bisher.ContainsKey(z.SollwertId))];

            // Noch vor den Werten: Nie darf die Einrichtung als fertig gelten, wenn ein Wert fehlt oder unbegründet abweicht.
            var begruendet = Begruendete();
            geoeffnet = _anlage.OeffneSchritte([.. unklar.Concat(gewaehlt.Where(z => z.Zustand == Lesezustand.Abweichung
                && !(begruendet.Contains(z.SollwertId) && Gleich(bisher.GetValueOrDefault(z.SollwertId), z.Wert))))
                .Select(z => z.SollwertId)]);

            // Dann löschen: Scheitert danach etwas, steht wenigstens kein überholter Wert mehr als geprüft da.
            foreach (var zeile in unklar)
            {
                _haupt.Dienste.Entscheide.SetzeZurueck(_anlage.Id, zeile.SollwertId);
                _haupt.Dienste.Anlagen.LoescheIstwert(_anlage.Id, zeile.SollwertId);
            }

            foreach (var zeile in gewaehlt)
            {
                var ist = bisher.GetValueOrDefault(zeile.SollwertId);
                if (!Gleich(ist, zeile.Wert))
                {
                    _haupt.Dienste.Entscheide.SetzeZurueck(_anlage.Id, zeile.SollwertId);
                }
                else if (ist!.Herkunft == Herkunft.Abgetippt)
                {
                    // Das Gerät bestätigt die Eingabe, ersetzt sie aber nicht. Nur vorgesehen ist sie damit nicht mehr.
                    _haupt.Dienste.Vorgesehen.Vergiss(_anlage.Id, zeile.SollwertId);
                    continue;
                }

                // «10.0» statt «10» ist derselbe Wert, ein Entscheid dazu bleibt.
                _haupt.Dienste.Anlagen.SpeichereIstwert(new Istwert(_anlage.Id, zeile.SollwertId,
                    Gleich(ist, zeile.Wert) ? ist!.Wert : zeile.Wert!, _haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
                _haupt.Dienste.Vorgesehen.Vergiss(_anlage.Id, zeile.SollwertId);
            }
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Die Werte sind nicht vollständig gespeichert: {e.Message}";
            return;
        }

        // Was der Installateur eingegeben hat, bleibt. Nur die eigene Angabe zur Firmware hält die App aktuell.
        var geraet = _auslesung!.Geraet;
        if (string.IsNullOrWhiteSpace(_anlage.Seriennummer))
        {
            _anlage.Seriennummer = geraet.Seriennummer;
        }

        if (geraet.Firmware.Length > 0 && Firmwarevergleich.IstVonDerApp(_anlage.Firmware))
        {
            _anlage.Firmware = geraet.Firmware;
        }

        _anlage.UebernimmEingaben();
        MeldeSpeicherfehler();
        try
        {
            Firmwarevergleich.Merke(_haupt.Dienste, _anlage.Gespeichert, geraet);
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Die Firmware ist nicht gespeichert: {e.Message}";
        }

        try
        {
            _anlage.Aktualisiere();
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Die gespeicherten Werte lassen sich nicht lesen: {e.Message}";
        }

        Uebernommen = string.Join(" ", new[]
        {
            gewaehlt.Count == 1 ? "1 Wert übernommen." : $"{gewaehlt.Count} Werte übernommen.",
            unklar.Count == 0 ? "" : $"Kein eindeutiger Wert, gilt als nicht geprüft: {Namen(unklar)}.",
            geoeffnet.Count == 0 ? ""
                : $"In der Einrichtung wieder offen: {string.Join(", ", geoeffnet.Select(s => $"{s.Nr} {s.Titel}"))}.",
            alt.Count == 0 ? "" : $"Nicht gelesen, der alte Wert bleibt: {Namen(alt)}.",
        }.Where(t => t.Length > 0));

        // Die Hinweise zu den gespeicherten Werten stimmen nicht mehr. Die Auswahl bleibt.
        ZeigeWerte(gewaehlt.Select(z => z.SollwertId).ToHashSet());

        // «A» oder «Batt» ist erst mit der Seite eindeutig.
        static string Namen(IEnumerable<Lesezeile> zeilen) => string.Join("; ", zeilen.Select(z => $"{z.Seite}, {z.Feld}"));
    }

    // Sollwerte, bei denen zum gespeicherten Wert eine Begründung für die Abweichung steht.
    private HashSet<string> Begruendete()
    {
        var dienste = _haupt.Dienste;
        var anlage = _anlage.Gespeichert;
        return dienste.Entscheide.Gueltige(anlage.Id, Auswahl.Berechne(dienste.Modul, anlage.Eckdaten),
                Pruefstand.Lies(dienste, anlage)?.Vorschlaege ?? [])
            .Where(e => e.Value.Entscheid == Entscheid.Abgelehnt).Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
    }

    private static bool Gleich(Istwert? ist, string? wert) =>
        ist is not null && wert is not null && Werteingabe.Gleich(ist.Wert, wert);

    /// <summary>Wo der Testbericht liegt, oder warum er nicht gespeichert ist.</summary>
    [ObservableProperty]
    public partial string Berichtstand { get; private set; } = Berichtshinweis;

    [RelayCommand]
    private async Task SpeichereBericht()
    {
        if (Testbericht is not { } text || _haupt.Dialoge is not { } dialoge)
        {
            return;
        }

        try
        {
            if (await dialoge.SpeichereText("Testbericht speichern", TestberichtName) is { } pfad)
            {
                await Task.Run(() => Dateiablage.Schreibe(pfad, strom => strom.Write(Encoding.UTF8.GetBytes(text))));
                Berichtstand = $"Gespeichert als «{Path.GetFileName(pfad)}».";
            }
        }
        catch (Exception e)
        {
            Berichtstand = $"Nicht gespeichert: {e.Message}";
        }
    }

    private bool KannUebernehmen => !Laeuft && Verglichen && HatZeilen && !FalschesGeraet;

    [RelayCommand]
    private void ZurPruefung() => _haupt.OeffneReiter(ReiterId.Pruefung);

    [RelayCommand]
    private void ZuGeraeteinfo() => _haupt.OeffneReiter(ReiterId.Geraeteinfo);

    [RelayCommand]
    private void ZuLive() => _haupt.OeffneReiter(ReiterId.Live);

    // Es läuft immer nur eines. Abbrechen und Verlassen enden ohne Meldung.
    private async Task Fuehre(string taetigkeit, Func<CancellationToken, Task> arbeit)
    {
        Leere();
        Taetigkeit = taetigkeit;
        using var lauf = CancellationTokenSource.CreateLinkedTokenSource(_ende.Token);
        _lauf = lauf;
        try
        {
            await arbeit(lauf.Token);
        }
        catch (OperationCanceledException)
        {
            Leere();
        }
        catch (VerbindungsFehler e)
        {
            ZeigeHilfe(Verbindungshilfe.Rate(null, LiesFormular() ?? new Verbindungsangaben(), e));
        }
        catch (Exception e) when (e is SocketException or NetworkInformationException)
        {
            ZeigeHilfe(new Hilfe(Systemtexte.Hier.KeinNetz,
                [new Tipp("Prüfen, ob der Laptop mit dem Netz verbunden ist, und nochmals suchen.")]));
        }
        finally
        {
            _lauf = null;
            Taetigkeit = null;
        }
    }

    private void Leere()
    {
        _auslesung = null;
        Hilfe = null;
        Tipps = [];
        Treffer = [];
        Geraetename = null;
        Geraetezusatz = "";
        Seriennummerwarnung = null;
        Modellkonflikt = null;
        Zeilen = [];
        Zusammenfassung = "";
        Verglichen = false;
        Uebernommen = null;
        Testbericht = null;
        Berichtstand = Berichtshinweis;
    }

    private Verbindungsangaben? LiesFormular()
    {
        var angaben = Verbindungsangaben.Lies(IpText, SerieText, AdresseText,
            Enum.Parse<Verbindungsart>(ArtWahl.Id!), FirmwareText, ModellWahl.Id, out var fehler);
        IpFehler = fehler.GetValueOrDefault(Angabe.IpAdresse);
        SerieFehler = fehler.GetValueOrDefault(Angabe.LoggerSeriennummer);
        AdresseFehler = fehler.GetValueOrDefault(Angabe.ModbusAdresse);
        FormularOffen |= angaben is null;
        return angaben;
    }

    // Ohne Ablage geht nur das Merken verloren, verbinden lässt sich trotzdem.
    private void Merke(Verbindungsangaben angaben)
    {
        try
        {
            _haupt.Dienste.Anlagen.MerkeVerbindung(_anlage.Id, angaben);
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Die Angaben zur Verbindung sind nicht gespeichert: {e.Message}";
        }
    }

    // Mehrere Geräte: Antwortet genau ein bekannter Wechselrichter, ist die Wahl klar.
    private async Task Waehle(IReadOnlyList<Fund> funde, Verbindungsangaben angaben, CancellationToken ct)
    {
        var geprueft = new List<(Fund Fund, Geraet? Geraet, Hilfe? Hilfe)>();
        foreach (var fund in funde)
        {
            Taetigkeit = $"Prüft Gerät {geprueft.Count + 1} von {funde.Count}";

            // Ein von Hand gewähltes Modell würde hier jedes fremde Gerät zum Deye machen.
            var versuch = await _zugang.VerbindeAsync(fund, FuerFund(fund, angaben) with { ModellId = null }, ct);
            geprueft.Add((fund, versuch.Sitzung?.Geraet, versuch.Hilfe));
            if (versuch.Sitzung is { } sitzung)
            {
                await sitzung.DisposeAsync();
            }
        }

        var bekannte = geprueft.Where(g => g.Geraet?.ModellId is not null).ToList();
        if (bekannte.Count == 1)
        {
            await Lies(bekannte[0].Fund, angaben, ct);
            return;
        }

        Treffer =
        [
            .. geprueft.Select(g => new Treffer(
                g.Geraet?.ModellId is { } id ? Modellname(id) : "Nicht erkannt",
                string.Join(", ", new[]
                {
                    g.Fund.Ip.ToString(), g.Geraet is { ModellId: not null } ? g.Geraet.Seriennummer : g.Hilfe?.Meldung,
                }.Where(t => !string.IsNullOrEmpty(t))),
                new AsyncRelayCommand(() => Fuehre("Liest die Einstellungen",
                    abbruch => Lies(g.Fund, angaben, abbruch))))),
        ];
    }

    // Eine eingetippte Seriennummer hilft nur dort, wo der Logger keine nennt.
    private static Verbindungsangaben FuerFund(Fund fund, Verbindungsangaben angaben) =>
        angaben with { Ip = fund.Ip, LoggerSerie = fund.LoggerSerie ?? angaben.LoggerSerie };

    private async Task Lies(Fund? fund, Verbindungsangaben angaben, CancellationToken ct)
    {
        Taetigkeit = "Verbindet und liest die Einstellungen";
        if (fund is not null)
        {
            angaben = FuerFund(fund, angaben);
            IpText = angaben.Ip!.ToString();
            SerieText = angaben.LoggerSerie?.ToString(CultureInfo.InvariantCulture) ?? "";
        }

        Merke(angaben);
        var versuch = await _zugang.VerbindeAsync(fund, angaben, ct);
        if (versuch.Hilfe is { } hilfe)
        {
            ZeigeHilfe(hilfe);
        }

        if (versuch.Sitzung is not { } sitzung)
        {
            return;
        }

        await using (sitzung)
        {
            var auslesung = await sitzung.LiesAsync(ct);
            Livewerte? live = null;
            Geraeteinfo? info = null;
            if (sitzung.Geraet.ModellId is not null)
            {
                try
                {
                    live = await sitzung.LiveAsync(ct);
                    info = await sitzung.InfoAsync(ct);
                }
                catch (VerbindungsFehler)
                {
                    // Die Einstellungen sind da. Im Testbericht fehlt dann nur der Rest.
                }
            }

            ct.ThrowIfCancellationRequested();
            _auslesung = auslesung;
            Testbericht = (_haupt.IstDemo ? Demohinweis : "") + DeyeLesen.Testbericht.Schreibe(auslesung, live, Registerkarte.Eingebettet,
                _haupt.Dienste.Jetzt, angaben, info);
        }

        ZeigeWerte();
    }

    private void ZeigeHilfe(Hilfe hilfe)
    {
        Hilfe = hilfe;
        Tipps = [.. hilfe.Tipps.Select(t => new Tippzeile(t.Text, t.Feld is not null, new RelayCommand(() =>
        {
            FormularOffen = true;
            FeldGewuenscht?.Invoke(t.Feld!.Value);
        })))];
        FormularOffen |= hilfe.Tipps.Any(t => t.Feld is not null);
    }

    // Der Vergleich am Display galt für die Auswahl von vorhin.
    partial void OnZeilenChanged(IReadOnlyList<Lesezeile> value)
    {
        foreach (var zeile in value)
        {
            zeile.PropertyChanged += (_, e) => Verglichen &= e.PropertyName != nameof(Lesezeile.Uebernehmen);
        }
    }

    /// <param name="auswahl">Die angewählten Zeilen. Ohne sie wählt die App vor.</param>
    private void ZeigeWerte(IReadOnlySet<string>? auswahl = null)
    {
        try
        {
            BaueWerte(auswahl);
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Zeilen = [];
            _haupt.Meldung = $"Die gespeicherten Werte lassen sich nicht lesen: {e.Message}";
        }
    }

    private void BaueWerte(IReadOnlySet<string>? auswahl)
    {
        if (_auslesung is not { Geraet: { ModellId: { } id } geraet } auslesung)
        {
            return;
        }

        Geraetename = Modellname(id);
        Geraetezusatz = string.Join(", ", new[]
        {
            geraet.ModellVonHand ? "Modell von Hand gewählt" : "",
            geraet.Seriennummer.Length > 0 ? $"Seriennummer {geraet.Seriennummer}" : "",
        }.Where(t => t.Length > 0));

        Seriennummerwarnung = Seriennummern.Warnung(_anlage.Seriennummer, geraet.Seriennummer);

        var modul = _haupt.Dienste.Modul;
        var eckdaten = _anlage.Eckdaten;
        KannAnpassen = eckdaten.ModellId != id;
        Modellkonflikt = eckdaten.ModellId.Length == 0
                ? "In den Eckdaten ist noch kein Modell gewählt. Ohne Modell gibt es keinen Vergleich."
            : KannAnpassen ? $"In den Eckdaten steht {Anzeige.Geraet(modul, eckdaten)}. "
                + "Mit den Sollwerten eines anderen Modells wird nicht verglichen."
            : Auswahl.Fehlt(modul, eckdaten) is { Count: > 0 } fehlt
                ? $"Für den Vergleich fehlt bei den Eckdaten noch: {string.Join(", ", fehlt)}. Danach nochmals auslesen."
            : null;
        if (Modellkonflikt is not null
            || Auswahl.Pruefe(modul, eckdaten, Istwertleser.FuerPruefung(auslesung.Werte)) is not { } pruefung)
        {
            Zeilen = [];
            return;
        }

        var orte = Menueorte.Lies(_anlage.Schritte);
        var soll = Auswahl.Berechne(modul, eckdaten).Werte.ToDictionary(w => w.Id);
        var abweichend = pruefung.Vorschlaege.Select(v => v.SollwertId).ToHashSet();
        var ungeprueft = pruefung.NichtGeprueft.ToHashSet();
        var erfasst = _haupt.Dienste.Anlagen.Istwerte(_anlage.Id).ToDictionary(i => i.SollwertId);

        // In der Reihenfolge der Menüs, damit man am Display von oben nach unten vergleichen kann.
        Zeilen = [.. auslesung.Werte.OrderBy(w => orte.Keys.ToList().IndexOf(w.SollwertId)).Select(Baue)];
        Zusammenfassung = Fasse(Zeilen.Count(z => z.WeichtAb),
            Zeilen.Count(z => z.Zustand is Lesezustand.KeinVergleich or Lesezustand.NichtDeutbar
                or Lesezustand.NichtGelesen));
        VonHand = string.Join("; ", orte
            .Where(o => Registerkarte.Eingebettet.VonHand.Contains(o.Key) && o.Key != Inbetriebnahme)
            .GroupBy(o => o.Value.Seite)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(o => o.Value.Feld))}"));

        Lesezeile Baue(Lesewert w)
        {
            var wert = w.Stand == Lesestand.Gelesen ? w.Wert : null;
            var ziel = soll.GetValueOrDefault(w.SollwertId);
            var bestaetigt = ziel is { Wert: not null, Status: RegelStatus.Bestaetigt };
            var zustand = w.Stand == Lesestand.Uneinheitlich ? Lesezustand.Uneinheitlich
                : w.Stand == Lesestand.NichtDeutbar ? Lesezustand.NichtDeutbar
                : wert is null ? Lesezustand.NichtGelesen
                : abweichend.Contains(w.SollwertId) ? Lesezustand.Abweichung
                : ungeprueft.Contains(w.SollwertId) || !bestaetigt ? Lesezustand.KeinVergleich
                : Lesezustand.Stimmt;
            var ist = erfasst.GetValueOrDefault(w.SollwertId);
            var vonHand = ist is { Herkunft: Herkunft.Abgetippt } && !Gleich(ist, wert);
            var (_, seite, feld) = orte.GetValueOrDefault(w.SollwertId) ?? new Menueort("", "", w.SollwertId);
            return new Lesezeile(w.SollwertId, feld, seite, wert,
                wert is null ? "–" : Anzeige.Wert(wert, w.Einheit),
                bestaetigt ? Anzeige.Wert(ziel!.Wert!, ziel.Einheit) : "offen", zustand,
                string.Join("\n", new[] { w.Hinweis, Bisher(w, ist, vonHand) }.Where(t => t.Length > 0)),
                uebernehmen: wert is not null && (auswahl?.Contains(w.SollwertId) ?? !vonHand));
        }

        // Was schon gespeichert ist und was beim Übernehmen damit geschieht.
        static string Bisher(Lesewert w, Istwert? ist, bool vonHand)
        {
            if (ist is null || (w.Stand == Lesestand.Gelesen && !vonHand))
            {
                return ist?.Herkunft == Herkunft.Abgetippt ? "Von Hand erfasst, stimmt mit dem Gerät überein." : "";
            }

            var text = $"{(vonHand ? "Von Hand erfasst" : "Früher ausgelesen")}: {Anzeige.Wert(ist.Wert, w.Einheit)}";
            return w.Stand switch
            {
                Lesestand.Gelesen => text,
                Lesestand.NichtGelesen =>
                    $"{text}. Alter Wert vom {ist.Zeit.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}, er bleibt gespeichert.",
                _ => $"{text}. Wird beim Übernehmen gelöscht, der Wert gilt dann als nicht geprüft.",
            };
        }
    }

    private static string Fasse(int abweichend, int offen) => (abweichend switch
    {
        0 => "Keine Abweichung gefunden",
        1 => "1 Wert weicht ab",
        _ => $"{abweichend} Werte weichen ab",
    }) + (offen switch
    {
        0 => "",
        1 => ", 1 Wert ohne Vergleich",
        _ => $", {offen} Werte ohne Vergleich",
    });

    private string Modellname(string id) => _haupt.Dienste.Modul.Modelle.First(m => m.Id == id).Name;
}
