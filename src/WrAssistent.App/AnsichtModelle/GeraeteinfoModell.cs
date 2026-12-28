using System.Globalization;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Verbindung;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Zeigt, was der Wechselrichter über sich selbst sagt: Firmware, Zustand, Meldungen, Energie, Batterie, Netz.
/// Liest beim Öffnen und auf Knopfdruck. Gespeichert wird nur die
/// Firmware, für die Übersicht aller Anlagen.
/// </summary>
public sealed partial class GeraeteinfoModell : ObservableObject, IDisposable
{
    // Ab hier lohnt es sich, die Uhr zu stellen. Kleinere Abweichungen entstehen schon beim Einstellen von Hand.
    private static readonly TimeSpan Uhrgrenze = TimeSpan.FromMinutes(5);

    // Diese Gruppen stehen links, der Rest rechts. So werden beide Spalten etwa gleich hoch.
    private static readonly string[] LinkeGruppen = ["Gerät", "Firmware", "Zustand", "Solareingänge"];

    private readonly HauptModell _haupt;
    private readonly AnlageModell _anlage;
    private readonly Geraetezugang _zugang;
    private readonly Verbindungsangaben? _angaben;
    private readonly CancellationTokenSource _ende = new();

    public GeraeteinfoModell(HauptModell haupt, AnlageModell anlage, Geraetezugang zugang)
    {
        _haupt = haupt;
        _anlage = anlage;
        _zugang = zugang;
        _angaben = haupt.Dienste.Anlagen.Verbindungsangaben(anlage.Id);
        BrauchtVerbindung = _angaben?.Ip is null;
        Lauf = BrauchtVerbindung ? Task.CompletedTask : Lies();
    }

    /// <summary>Das erste Lesen. Endet auch, wenn die Seite vorher verlassen wird.</summary>
    public Task Lauf { get; }

    /// <summary>Für diese Anlage ist noch kein Gerät bekannt.</summary>
    public bool BrauchtVerbindung { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Verbindet))]
    [NotifyCanExecuteChangedFor(nameof(AktualisiereCommand))]
    public partial bool Liest { get; private set; }

    /// <summary>Es liest, und es gibt noch nichts zu zeigen.</summary>
    public bool Verbindet => Liest && !HatWerte;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Verbindet))]
    public partial bool HatWerte { get; private set; }

    [ObservableProperty]
    public partial Hilfe? Hilfe { get; private set; }

    /// <summary>Gesetzt, wenn das letzte Aktualisieren nicht ging und ältere Werte stehen.</summary>
    [ObservableProperty]
    public partial string? Unterbruch { get; private set; }

    /// <summary>Gesetzt, wenn das Gerät einzelne Bereiche nicht geliefert hat.</summary>
    [ObservableProperty]
    public partial bool Unvollstaendig { get; private set; }

    [ObservableProperty]
    public partial string Stand { get; private set; } = "";

    [ObservableProperty]
    public partial string Leistung { get; private set; } = "";

    [ObservableProperty]
    public partial string Zustand { get; private set; } = "";

    /// <summary>Leer, wenn das Gerät keine nennt.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatSeriennummer))]
    public partial string Seriennummer { get; private set; } = "";

    public bool HatSeriennummer => Seriennummer.Length > 0;

    /// <summary>Gesetzt, wenn die Werte vielleicht von einer anderen Anlage stammen.</summary>
    [ObservableProperty]
    public partial string? Seriennummerwarnung { get; private set; }

    [ObservableProperty]
    public partial string Meldungstitel { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatMeldungen))]
    public partial IReadOnlyList<Geraetemeldung> Meldungen { get; private set; } = [];

    public bool HatMeldungen => Meldungen.Count > 0;

    [ObservableProperty]
    public partial IReadOnlyList<Energiezeile> Energie { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Links), nameof(Rechts))]
    public partial IReadOnlyList<Infogruppe> Gruppen { get; private set; } = [];

    public IEnumerable<Infogruppe> Links => [.. Gruppen.Where(g => LinkeGruppen.Contains(g.Titel))];

    public IEnumerable<Infogruppe> Rechts => [.. Gruppen.Where(g => !LinkeGruppen.Contains(g.Titel))];

    [ObservableProperty]
    public partial string Uhr { get; private set; } = "";

    [ObservableProperty]
    public partial string Uhrvergleich { get; private set; } = "";

    [ObservableProperty]
    public partial bool UhrFalsch { get; private set; }

    /// <summary>Wie die Firmware zur bestätigten Version steht. Null, wenn sie nicht gemerkt werden konnte.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FirmwareWarnt))]
    public partial Firmwareurteil? Firmware { get; private set; }

    public bool FirmwareWarnt => Firmware is { Lage: Firmwarelage.UpdatePruefen };

    public void Dispose() => _ende.Cancel();

    [RelayCommand]
    private void ZurFirmware() => _haupt.OeffneFirmware();

    [RelayCommand]
    private void ZumAuslesen() => _haupt.OeffneReiter(ReiterId.Auslesen);

    [RelayCommand(CanExecute = nameof(KannAktualisieren))]
    private Task Aktualisiere() => Lies();

    private bool KannAktualisieren => !Liest && !BrauchtVerbindung;

    private async Task Lies()
    {
        var ct = _ende.Token;
        Liest = true;
        Hilfe = null;
        try
        {
            var versuch = await _zugang.VerbindeAsync(null, _angaben!, ct);
            await using var sitzung = versuch.Sitzung;
            ct.ThrowIfCancellationRequested();
            if (sitzung?.Geraet.ModellId is null)
            {
                Melde(versuch.Hilfe ?? new Hilfe("Das Gerät antwortet nicht.", []));
                return;
            }

            var info = await sitzung.InfoAsync(ct);
            ct.ThrowIfCancellationRequested();
            Zeige(info);
        }
        catch (OperationCanceledException)
        {
            // Seite verlassen.
        }
        catch (Exception e) when (e is VerbindungsFehler or SocketException)
        {
            Melde(new Hilfe(e is VerbindungsFehler
                ? "Das Gerät meldet sich, liefert aber keine Informationen."
                : Systemtexte.Hier.KeinNetz, []));
        }
        finally
        {
            Liest = false;
        }
    }

    private void Melde(Hilfe hilfe)
    {
        if (HatWerte)
        {
            Unterbruch = $"Die Werte sind nicht aktualisiert, sie sind von {Stand}. {hilfe.Meldung}";
        }
        else
        {
            Hilfe = hilfe;
        }
    }

    private void Zeige(Geraeteinfo info)
    {
        var jetzt = _haupt.Dienste.Jetzt;
        Unterbruch = null;
        Unvollstaendig = info.Fehler.Count > 0;
        Stand = jetzt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Leistung = $"{info.Geraet.LeistungKw?.ToString("0.#", CultureInfo.InvariantCulture)}\u00a0kW";
        Zustand = LiveModell.Zustandstext(info.Zustand);
        Seriennummer = info.Geraet.Seriennummer;
        Seriennummerwarnung = Seriennummern.Warnung(_anlage.Seriennummer, Seriennummer);
        Meldungen = info.Meldungen ?? [];
        Meldungstitel = info.Meldungen is null ? "Meldungen nicht gelesen" : Zaehle(Meldungen);
        Energie = info.Energie;
        Gruppen = info.Gruppen;
        Uhr = info.Uhr?.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) ?? Geraeteinfo.NichtGelesen;
        var abweichung = info.Uhr - jetzt.DateTime;
        UhrFalsch = abweichung?.Duration() > Uhrgrenze;
        Uhrvergleich = abweichung is { } a ? Vergleiche(a) : "";
        MerkeFirmware(info.Geraet);
        HatWerte = true;
    }

    private void MerkeFirmware(Geraet geraet)
    {
        Firmware = null;
        try
        {
            var firmware = _haupt.Dienste.Firmware;
            Firmwarevergleich.Merke(_haupt.Dienste, _anlage.Gespeichert, geraet);
            if (Seriennummerwarnung is null && geraet.Version is not null)
            {
                Firmware = Firmwarevergleich.Beurteile(_anlage.Gespeichert, firmware.Staende().GetValueOrDefault(_anlage.Id),
                    firmware.Freigaben());
            }
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Die Firmware ist nicht gespeichert: {e.Message}";
        }
    }

    private static string Zaehle(IReadOnlyList<Geraetemeldung> meldungen)
    {
        var fehler = meldungen.Count(m => m.Fehler);
        var warnungen = meldungen.Count - fehler;
        return (fehler, warnungen) switch
        {
            (0, 0) => "Keine Warnungen und keine Fehler",
            (_, 0) => $"{fehler} Fehler",
            (0, _) => Warnungen(),
            _ => $"{fehler} Fehler, {Warnungen()}",
        };

        string Warnungen() => warnungen == 1 ? "1 Warnung" : $"{warnungen} Warnungen";
    }

    private static string Vergleiche(TimeSpan abweichung)
    {
        var minuten = (int)Math.Round(abweichung.Duration().TotalMinutes);
        return minuten switch
        {
            0 => "stimmt mit dem Laptop überein",
            > 24 * 60 => "geht mehr als einen Tag falsch",
            _ => $"geht {(minuten >= 60 ? $"{minuten / 60} Std. " : "")}{minuten % 60} Min. "
                + (abweichung > TimeSpan.Zero ? "vor" : "nach"),
        };
    }
}
