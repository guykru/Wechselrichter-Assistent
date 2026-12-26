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

    // Fällt die Verbindung mitten im Lesen ganz weg, wird nicht jeder Block einzeln versucht.
    [Fact]
    public async Task Ausfall_mittendrin_endet_bald()
    {
        var nummer = 0;
        await using var geraet = new DeyeAttrappe(true, Beispiel.Lv15())
        {
            Sende = a => ++nummer > 3 ? [] : [a],
        };
        await using var leser = await Verbinde(geraet, 200);

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Ausleser.LiesAsync(leser, Ct));
        Assert.InRange(geraet.Anfragen.Count, 4, 7);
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
