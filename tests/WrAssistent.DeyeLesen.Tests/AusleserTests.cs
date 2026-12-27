using System.Net;
using WrAssistent.Attrappe;
using WrAssistent.Deye;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen.Tests;

public class AusleserTests
{
    private static readonly Ausleser Ausleser =
        new(Registerkarte.Eingebettet, Regelleser.LadeEingebettet().Modelle);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<IRegisterLeser> Verbinde(DeyeAttrappe geraet, int fristMs = 2000) =>
        await SolarmanLeser.VerbindeAsync(IPAddress.Loopback, geraet.Port, DeyeAttrappe.Serie, 1,
            TimeSpan.FromMilliseconds(fristMs), Ct);

    [Fact]
    public async Task Liest_alles_ueber_das_Netz()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var leser = await Verbinde(geraet);

        var auslesung = await Ausleser.LiesAsync(leser, Ct);

        Assert.Equal("lv-15", auslesung.Geraet.ModellId);
        Assert.Equal(15, Istwertleser.FuerPruefung(auslesung.Werte).Count);
        Assert.Empty(auslesung.Fehler);
        Assert.All(geraet.Anfragen, a => Assert.Equal(3, a[0]));
    }

    [Fact]
    public async Task Live_ueber_das_Netz()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        geraet.Register[588] = 77;
        await using var leser = await Verbinde(geraet);

        var live = await Ausleser.LiveAsync(leser, await Ausleser.ErkenneAsync(leser, Ct), Ct);

        Assert.Equal(77, live.BatterieProzent);
        Assert.Equal(0, live.SolarW);
    }

    [Fact]
    public async Task Geraeteinfo_ueber_das_Netz_nur_lesend()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.MitInfo());
        await using var leser = await Verbinde(geraet);

        var info = await Ausleser.InfoAsync(leser, await Ausleser.ErkenneAsync(leser, Ct), Ct);

        Assert.Empty(info.Fehler);
        Assert.Empty(info.Meldungen!);
        Assert.DoesNotContain(info.Gruppen.SelectMany(g => g.Zeilen), z => z.Wert == Geraeteinfo.NichtGelesen);
        Assert.All(geraet.Anfragen, a =>
        {
            Assert.Equal(3, a[0]);
            Assert.InRange((a[3] << 8) | a[4], 1, 16);
        });
    }

    // Kennt eine Firmware einen Block nicht, bleibt der Rest brauchbar.
    [Fact]
    public async Task Geraeteinfo_mit_fehlendem_Block()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.MitInfo());
        geraet.Gesperrt.Add(210);
        await using var leser = await Verbinde(geraet);

        var info = await Ausleser.InfoAsync(leser, await Ausleser.ErkenneAsync(leser, Ct), Ct);

        Assert.Contains("210", Assert.Single(info.Fehler));
        Assert.Equal(Betriebszustand.Normal, info.Zustand);
        Assert.Contains(info.Gruppen.Single(g => g.Titel == "Batterie").Zeilen,
            z => z is { Name: "BMS", Wert: Geraeteinfo.NichtGelesen });
    }

    [Fact]
    public async Task Geraeteinfo_von_einem_verschwundenen_Geraet_wirft()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.MitInfo());
        await using var leser = await Verbinde(geraet, 300);
        var erkannt = await Ausleser.ErkenneAsync(leser, Ct);
        geraet.Sende = _ => [];

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Ausleser.InfoAsync(leser, erkannt, Ct));
    }

    // Eine Wärmepumpe oder ein Zähler am Port 502.
    [Fact]
    public async Task Fremdes_Geraet_wird_nicht_weiter_gelesen()
    {
        await using var geraet = new DeyeAttrappe(true, new Dictionary<ushort, ushort> { [0] = 0x0ABC });
        await using var leser = await Verbinde(geraet);

        var auslesung = await Ausleser.LiesAsync(leser, Ct);

        Assert.Null(auslesung.Geraet.ModellId);
        Assert.Empty(auslesung.Werte);
        Assert.All(geraet.Anfragen, a => Assert.InRange((a[1] << 8) | a[2], 0, 22));
    }

    [Fact]
    public async Task Teilausfall()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        geraet.Gesperrt.Add(340);
        await using var leser = await Verbinde(geraet);

        var auslesung = await Ausleser.LiesAsync(leser, Ct);

        Assert.Equal(Lesestand.NichtGelesen, auslesung.Werte.Single(w => w.SollwertId == "solar.max").Stand);
        Assert.Equal(14, Istwertleser.FuerPruefung(auslesung.Werte).Count);
        Assert.Contains("340", Assert.Single(auslesung.Fehler));
    }

    // WLAN-Logger verlieren einzelne Antworten, ein zweiter Versuch genügt dann.
    [Fact]
    public async Task Eine_verlorene_Antwort_wird_wiederholt()
    {
        var nummer = 0;
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15())
        {
            Sende = a => ++nummer == 4 ? [] : [a],
        };
        await using var leser = await Verbinde(geraet, 400);

        var auslesung = await Ausleser.LiesAsync(leser, Ct);

        Assert.Empty(auslesung.Fehler);
        Assert.Equal(15, Istwertleser.FuerPruefung(auslesung.Werte).Count);
    }

    // Sonst wartet man bei einem toten Gerät jede Frist einzeln ab.
    [Fact]
    public async Task Totes_Geraet_bricht_bei_der_Erkennung_ab()
    {
        await using var geraet = new DeyeAttrappe(true) { Sende = _ => [] };
        await using var leser = await Verbinde(geraet, 200);

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Ausleser.LiesAsync(leser, Ct));
        Assert.Equal(2, geraet.Anfragen.Count);
    }

    // Manche Geräte schweigen bei unbekannten Registern, statt einen Fehler zu melden.
    [Fact]
    public async Task Schweigen_am_Schluss_verwirft_das_Gelesene_nicht()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        geraet.Stumm.Add(340);
        geraet.Stumm.Add(178);
        await using var leser = await Verbinde(geraet, 2000);

        var auslesung = await Ausleser.LiesAsync(leser, Ct);

        Assert.Equal(14, Istwertleser.FuerPruefung(auslesung.Werte).Count);
        Assert.NotEmpty(auslesung.Fehler);
    }

    // Das Netz pendelt um 0 W. Tiefes und hohes Wort stammen dann aus verschiedenen Augenblicken.
    [Fact]
    public async Task Live_mischt_keine_Worte_aus_verschiedenen_Augenblicken()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        (geraet.Register[625], geraet.Register[690]) = (100, 0);
        var kippen = 1;
        geraet.VorAntwort = start =>
        {
            if (start == 625 && kippen-- > 0)
            {
                geraet.Register[690] = 0xFFFF;
                geraet.NachAntwort = () => geraet.Register[625] = 65536 - 200;
            }
        };
        await using var leser = await Verbinde(geraet);

        var live = await Ausleser.LiveAsync(leser, await Ausleser.ErkenneAsync(leser, Ct), Ct);

        Assert.Equal(-200, live.NetzW);
    }

    [Fact]
    public async Task Live_bleibt_leer_wenn_die_Worte_nie_passen()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        geraet.VorAntwort = start =>
        {
            if (start == 625)
            {
                geraet.Register[690] ^= 0xFFFF;
            }
        };
        await using var leser = await Verbinde(geraet);

        var live = await Ausleser.LiveAsync(leser, await Ausleser.ErkenneAsync(leser, Ct), Ct);

        Assert.Null(live.NetzW);
        Assert.Equal(0, live.AbgabeW);
    }

    [Fact]
    public async Task Live_meldet_wenn_das_Geraet_weg_ist()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var leser = await Verbinde(geraet, 2000);
        var erkannt = await Ausleser.ErkenneAsync(leser, Ct);
        geraet.Sende = _ => [];

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Ausleser.LiveAsync(leser, erkannt, Ct));
    }

    // Fällt die Verbindung mitten im Lesen ganz weg, wird nicht jeder Block einzeln versucht.
    [Fact]
    public async Task Ausfall_mittendrin_endet_bald()
    {
        var nummer = 0;
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15())
        {
            Sende = a => ++nummer > 3 ? [] : [a],
        };
        // Lang genug, dass auch ein ausgelasteter Rechner die ersten Antworten rechtzeitig bekommt.
        await using var leser = await Verbinde(geraet, 2000);

        var auslesung = await Ausleser.LiesAsync(leser, Ct);

        Assert.InRange(geraet.Anfragen.Count, 4, 7);
        Assert.Contains(auslesung.Werte, w => w.Stand == Lesestand.NichtGelesen);
        Assert.Equal(3, auslesung.Fehler.Count); // zwei Blöcke und der Abbruch
    }

    [Fact]
    public async Task Abbrechen()
    {
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15()) { Sende = _ => [] };
        await using var leser = await Verbinde(geraet, 5000);
        using var abbruch = new CancellationTokenSource(100);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ausleser.LiesAsync(leser, abbruch.Token));
    }
}
