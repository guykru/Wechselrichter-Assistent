using System.Net;
using WrAssistent.Attrappe;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeSchreiben.Tests;

public sealed class SchreibablaufTests
{
    private const ushort Solar = 340;

    private readonly List<string> _spur = [];
    private readonly Buch _buch;
    private readonly Sofortuhr _uhr = new();

    public SchreibablaufTests() => _buch = new Buch(_spur);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Hält fest, was wann gespeichert wurde, und kann beides verweigern.
    private sealed class Buch(List<string> spur) : IAenderungsprotokoll
    {
        public Exception? BeimBeginnen { get; set; }

        public Exception? BeimBeenden { get; set; }

        public (Auslesung Stand, Schreibposten Posten, Guid? Rueck)? Begonnen { get; private set; }

        public Schreibergebnis? Beendet { get; private set; }

        private readonly Guid _id = Guid.NewGuid();

        public Guid Beginne(Auslesung stand, Schreibposten posten, Guid? machtRueckgaengig)
        {
            if (BeimBeginnen is not null)
            {
                throw BeimBeginnen;
            }

            spur.Add("beginne");
            Begonnen = (stand, posten, machtRueckgaengig);
            return _id;
        }

        public void Beende(Guid id, Schreibergebnis ergebnis)
        {
            Assert.Equal(_id, id);
            if (BeimBeenden is not null)
            {
                throw BeimBeenden;
            }

            spur.Add("beende");
            Beendet = ergebnis;
        }
    }

    // Wartet nicht wirklich, merkt sich aber, wie lange es gedauert hätte.
    private sealed class Sofortuhr : TimeProvider
    {
        public List<TimeSpan> Pausen { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Pausen.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    private DeyeAttrappe Geraet(bool solarman = false, params (int Register, int Wert)[] anders)
    {
        var geraet = new DeyeAttrappe(solarman, Fall.Geraet([(Solar, 14000), .. anders]));
        geraet.VorAntwort = start =>
        {
            lock (_spur)
            {
                _spur.Add(geraet.Anfragen.Last()[0] == 0x10 ? $"schreibe {start}" : $"lies {start}");
            }
        };
        return geraet;
    }

    private static Task<Sitzung> Oeffne(DeyeAttrappe geraet, bool solarman = false) => Sitzung.OeffneAsync(
        new Fund(IPAddress.Loopback, solarman ? DeyeAttrappe.Serie : null, solarman, !solarman), new Verbindungsangaben(),
        new Ausleser(Registerkarte.Eingebettet, Fall.Modelle), Ct,
        new Suchports(0, solarman ? geraet.Port : 1, solarman ? 1 : geraet.Port), TimeSpan.FromMilliseconds(400));

    private Schreibablauf Ablauf(Sitzung sitzung) => new(sitzung, Fall.Plan(), _buch, _uhr);

    // Wie in der App: auslesen, anzeigen, den Posten zu «Max Solar Power» freigeben.
    private async Task<Schreibposten> Freigabe(Sitzung sitzung, string wert = "14500", string id = "solar.max")
    {
        var posten = Fall.Plan().Erstelle(await sitzung.LiesAsync(Ct), Fall.Anlage, [Fall.Ziel(id, wert)])[0];
        Assert.Equal(Postenstand.Schreibbar, posten.Stand);
        lock (_spur)
        {
            _spur.Clear();
        }

        return posten;
    }

    private static int Befehle(DeyeAttrappe geraet) => geraet.Anfragen.Count(a => a[0] == 0x10);

    private static int LesungenNachDemSchreiben(DeyeAttrappe geraet) =>
        geraet.Anfragen.SkipWhile(a => a[0] != 0x10).Skip(1).Count();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Auslesen_beginnen_ein_Befehl_zuruecklesen_beenden(bool solarman)
    {
        await using var geraet = Geraet(solarman);
        await using var sitzung = await Oeffne(geraet, solarman);
        var posten = await Freigabe(sitzung);

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Bestaetigt, ergebnis.Ausgang);
        Assert.Equal([14500], ergebnis.Gelesen!);
        Assert.Equal("", ergebnis.Hinweis);
        Assert.Same(ergebnis, _buch.Beendet);
        Assert.Equal(["beginne", "schreibe 340", "lies 340", "beende"], _spur[^4..]);
        Assert.Contains("lies 0", _spur[..^4]);
        Assert.Equal(14000, _buch.Begonnen!.Value.Stand.Register[Solar]);
        Assert.True(_buch.Begonnen.Value.Posten.IstGleich(posten));
        Assert.Equal(1, Befehle(geraet));
        Assert.Empty(_uhr.Pausen);
        Assert.Equal(14500, geraet.Register[Solar]);
    }

    [Fact]
    public async Task Speichern_scheitert_dann_kein_Befehl()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        _buch.BeimBeginnen = new IOException("Platte voll");

        await Assert.ThrowsAsync<IOException>(() => Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct));

        Assert.Equal(0, Befehle(geraet));
    }

    // 14 200 hat jemand inzwischen am Display eingestellt, 14 500 wäre schon das Ziel.
    [Theory]
    [InlineData(14200)]
    [InlineData(14500)]
    public async Task Inzwischen_geaendert(int stand)
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        geraet.Register[Solar] = (ushort)stand;

        await Abgebrochen(geraet, sitzung, posten);

        Assert.Equal(stand, geraet.Register[Solar]);
    }

    [Fact]
    public async Task Anderes_Geraet()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        geraet.Register[7] = 0x3032;

        var fehler = await Abgebrochen(geraet, sitzung, posten);

        Assert.Contains("Seriennummer", fehler.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nicht_schreibbarer_Posten()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);

        await Abgebrochen(geraet, sitzung, posten with { Stand = Postenstand.Gesperrt });
        await Abgebrochen(geraet, sitzung, posten with { Stand = Postenstand.SchonRichtig });
    }

    // Ein von Hand gebauter Posten mit fremdem Register oder Ziel kommt nicht durch.
    [Fact]
    public async Task Gefaelschter_Posten()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);

        await Abgebrochen(geraet, sitzung, posten with { Start = 178 });
        await Abgebrochen(geraet, sitzung, posten with { Nachher = [15000] });
        await Abgebrochen(geraet, sitzung, posten with { Ziel = Fall.Ziel("netz.code", "1") });
    }

    [Fact]
    public async Task Geraet_beim_Auslesen_nicht_erreichbar()
    {
        var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        await geraet.DisposeAsync();

        await Abgebrochen(geraet, sitzung, posten);
    }

    [Fact]
    public async Task Abbruch_vor_dem_Senden_hinterlaesst_nichts()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, new CancellationToken(true)));

        Assert.Null(_buch.Begonnen);
        Assert.Equal(0, Befehle(geraet));
    }

    [Fact]
    public async Task Abbruch_nach_dem_Senden_wird_zu_Ende_gefuehrt()
    {
        using var abbruch = new CancellationTokenSource();
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        geraet.VorAntwort = _ =>
        {
            if (geraet.Anfragen.Last()[0] == 0x10)
            {
                abbruch.Cancel();
            }
        };

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, abbruch.Token);

        Assert.Equal(Ausgang.Bestaetigt, ergebnis.Ausgang);
        Assert.Same(ergebnis, _buch.Beendet);
    }

    [Fact]
    public async Task Bestaetigt_aber_ignoriert()
    {
        await using var geraet = Geraet();
        geraet.Ignoriert.Add(Solar);
        await using var sitzung = await Oeffne(geraet);

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(await Freigabe(sitzung), Fall.Anlage, Ct);

        Assert.Equal(Ausgang.NichtUebernommen, ergebnis.Ausgang);
        Assert.Equal([14000], ergebnis.Gelesen!);
        Assert.Equal(3, LesungenNachDemSchreiben(geraet));
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)], _uhr.Pausen);
        Assert.Equal(1, Befehle(geraet));
    }

    [Fact]
    public async Task Spaet_uebernommen()
    {
        await using var geraet = Geraet();
        geraet.Ignoriert.Add(Solar);
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        geraet.VorAntwort = _ =>
        {
            if (LesungenNachDemSchreiben(geraet) == 2)
            {
                geraet.Register[Solar] = 14500;
            }
        };

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Bestaetigt, ergebnis.Ausgang);
        Assert.Equal(2, LesungenNachDemSchreiben(geraet));
    }

    // Der gespeicherte Stand ist die Sicherung. Fehlt darin etwas, das der Installateur vorher noch sah, wird nicht geschrieben.
    [Fact]
    public async Task Diesmal_unvollstaendig_gelesen()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var gezeigt = await sitzung.LiesAsync(Ct);
        var posten = await Freigabe(sitzung);
        geraet.Gesperrt.Add(178);

        var e = await Assert.ThrowsAsync<SchreibenAbgebrochen>(() =>
            Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct, gezeigt: gezeigt));

        Assert.Contains("nicht alle Werte", e.Message, StringComparison.Ordinal);
        Assert.Equal(0, Befehle(geraet));
        Assert.Null(_buch.Begonnen);
    }

    // Lesen geht, nur der Schreibbefehl wird abgelehnt.
    private static void LehntSchreibenAb(DeyeAttrappe geraet, byte code = 3)
    {
        geraet.Ignoriert.Add(Solar);
        geraet.Sende = antwort => antwort[7] == 0x10 ? [[.. antwort[..5], 3, antwort[6], 0x90, code]] : [antwort];
    }

    [Fact]
    public async Task Geraet_lehnt_ab()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        LehntSchreibenAb(geraet);

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Abgelehnt, ergebnis.Ausgang);
        Assert.Equal([14000], ergebnis.Gelesen!);
        Assert.Contains("Fehler 3", ergebnis.Hinweis, StringComparison.Ordinal);
        Assert.Equal(1, Befehle(geraet));
    }

    // Diese Fehler sagen nicht, dass das Gerät den Befehl verwirft: gestört, arbeitet noch, besetzt, Ziel antwortet nicht.
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(11)]
    public async Task Unklarer_Fehler_ist_keine_Ablehnung(byte code)
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        LehntSchreibenAb(geraet, code);

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.NichtUebernommen, ergebnis.Ausgang);
        Assert.Equal(3, LesungenNachDemSchreiben(geraet));
        Assert.Contains($"Fehler {code}", ergebnis.Hinweis, StringComparison.Ordinal);
        Assert.DoesNotContain("abgelehnt", ergebnis.Hinweis, StringComparison.Ordinal);
        Assert.Equal(1, Befehle(geraet));
    }

    [Fact]
    public async Task Unklarer_Fehler_und_spaet_uebernommen()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        LehntSchreibenAb(geraet, 11);
        geraet.VorAntwort = _ =>
        {
            if (LesungenNachDemSchreiben(geraet) == 2)
            {
                geraet.Register[Solar] = 14500;
            }
        };

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Bestaetigt, ergebnis.Ausgang);
        Assert.Equal(1, Befehle(geraet));
    }

    // «Abgelehnt» heisst «nichts geändert». Das behauptet die App nur, wenn sie es gelesen hat.
    [Fact]
    public async Task Abgelehnt_und_nicht_mehr_lesbar_ist_ungewiss()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        geraet.VorAntwort = _ =>
        {
            if (Befehle(geraet) == 1)
            {
                geraet.Gesperrt.Add(Solar);
            }
        };

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Ungewiss, ergebnis.Ausgang);
        Assert.Null(ergebnis.Gelesen);
    }

    [Fact]
    public async Task Antwort_fehlt_aber_der_Wert_stimmt()
    {
        await using var geraet = Geraet();
        geraet.StummNachSchreiben.Add(Solar);
        await using var sitzung = await Oeffne(geraet);

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(await Freigabe(sitzung), Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Bestaetigt, ergebnis.Ausgang);
        Assert.NotEqual("", ergebnis.Hinweis);
        Assert.Equal(1, Befehle(geraet));
    }

    [Fact]
    public async Task Antwort_und_Lesen_fehlen()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        geraet.Sende = antwort => geraet.Anfragen.Any(a => a[0] == 0x10) ? [] : [antwort];

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct);

        Assert.Equal(Ausgang.Ungewiss, ergebnis.Ausgang);
        Assert.Null(ergebnis.Gelesen);
        Assert.Same(ergebnis, _buch.Beendet);
        Assert.Equal(1, Befehle(geraet));
    }

    // Der Wert ist geschrieben, nur das Speichern scheiterte. Das Ergebnis geht mit dem Fehler nach oben.
    [Fact]
    public async Task Beende_scheitert()
    {
        await using var geraet = Geraet();
        await using var sitzung = await Oeffne(geraet);
        var posten = await Freigabe(sitzung);
        _buch.BeimBeenden = new IOException("Platte voll");

        var fehler = await Assert.ThrowsAsync<ErgebnisNichtGespeichert>(() =>
            Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct));

        Assert.Equal(Ausgang.Bestaetigt, fehler.Ergebnis.Ausgang);
        Assert.IsType<IOException>(fehler.InnerException);
        Assert.Null(_buch.Beendet);
    }

    [Fact]
    public async Task Alten_Wert_zurueckschreiben()
    {
        await using var geraet = Geraet(false, (146, 0x0001));
        await using var sitzung = await Oeffne(geraet);
        var erste = Guid.NewGuid();
        await Ablauf(sitzung).FuehreAusAsync(await Freigabe(sitzung, "alle ein", "wochentage"), Fall.Anlage, Ct);
        Assert.Equal(0x00FF, geraet.Register[146]);
        var zurueck = Fall.Plan().Rueckweg(await sitzung.LiesAsync(Ct), Fall.Anlage, "wochentage", [0x0001]);

        var ergebnis = await Ablauf(sitzung).FuehreAusAsync(zurueck, Fall.Anlage, Ct, erste);

        Assert.Equal(Ausgang.Bestaetigt, ergebnis.Ausgang);
        Assert.Equal(erste, _buch.Begonnen!.Value.Rueck);
        Assert.Equal(0x0001, geraet.Register[146]);
        Assert.Equal(2, Befehle(geraet));
    }

    private async Task<SchreibenAbgebrochen> Abgebrochen(DeyeAttrappe geraet, Sitzung sitzung, Schreibposten posten)
    {
        var fehler = await Assert.ThrowsAsync<SchreibenAbgebrochen>(() =>
            Ablauf(sitzung).FuehreAusAsync(posten, Fall.Anlage, Ct));
        Assert.Null(_buch.Begonnen);
        Assert.Equal(0, Befehle(geraet));
        return fehler;
    }
}
