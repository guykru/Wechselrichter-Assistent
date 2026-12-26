using System.Net;
using System.Net.Sockets;
using WrAssistent.Attrappe;
using WrAssistent.Deye;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen.Tests;

public class SitzungTests
{
    private static readonly Ausleser Ausleser =
        new(Registerkarte.Eingebettet, Regelleser.LadeEingebettet().Modelle);

    private static readonly Dictionary<ushort, ushort> Fremd = new() { [0] = 0x0ABC };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Fund Fund(uint? serie, bool port8899, bool port502) =>
        new(IPAddress.Loopback, serie, port8899, port502);

    [Theory]
    [InlineData(null, null, false, false, Zugang.Gesperrt)]
    [InlineData(1u, null, false, false, Zugang.Gesperrt)]
    [InlineData(null, null, true, false, Zugang.SeriennummerFehlt)]
    [InlineData(null, 7u, true, false, Zugang.Bereit)]
    [InlineData(7u, null, true, false, Zugang.Bereit)]
    [InlineData(null, null, false, true, Zugang.Bereit)] // Modbus TCP braucht keine Seriennummer
    public void Zugang_pruefen(uint? serie, uint? vonHand, bool port8899, bool port502, Zugang erwartet) =>
        Assert.Equal(erwartet, Sitzung.Pruefe(Fund(serie, port8899, port502), new(LoggerSerie: vonHand)));

    [Fact]
    public async Task Solarman_mit_gefundener_Seriennummer()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var sitzung = await Oeffne(Fund(DeyeAttrappe.Serie, true, false), null, logger, null);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
        Assert.Equal(15, (await sitzung.LiesAsync(Ct)).Werte.Count);
        Assert.Equal(0, (await sitzung.LiveAsync(Ct)).SolarW);
    }

    [Fact]
    public async Task Seriennummer_von_Hand()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var sitzung = await Oeffne(Fund(null, true, false), DeyeAttrappe.Serie, logger, null);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
    }

    [Fact]
    public async Task Falsche_Seriennummer()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Oeffne(Fund(null, true, false), 123, logger, null));
    }

    [Fact]
    public async Task Bei_zwei_Ports_zuerst_Modbus_Tcp()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var modbus = new DeyeAttrappe(false, Beispiel.Lv15());
        await using var sitzung = await Oeffne(Fund(DeyeAttrappe.Serie, true, true), null, logger, modbus);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
        Assert.Empty(logger.Anfragen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Weicht_auf_Solarman_aus(bool fremd)
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var modbus = new DeyeAttrappe(false, Fremd);
        if (!fremd)
        {
            modbus.Sende = _ => [];
        }

        await using var sitzung = await Oeffne(Fund(DeyeAttrappe.Serie, true, true), null, logger, modbus);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
    }

    [Fact]
    public async Task Fremdes_Geraet_bleibt_unbekannt()
    {
        await using var modbus = new DeyeAttrappe(false, Fremd);
        await using var sitzung = await Oeffne(Fund(null, false, true), null, null, modbus);

        Assert.Null(sitzung.Geraet.Art);
        Assert.Empty((await sitzung.LiesAsync(Ct)).Werte);
    }

    // Ohne erkannten Typ ist nicht sicher, was die Live-Register bedeuten.
    [Fact]
    public async Task Fremdes_Geraet_hat_keine_Live_Werte()
    {
        await using var modbus = new DeyeAttrappe(false, Fremd);
        await using var sitzung = await Oeffne(Fund(null, false, true), null, null, modbus);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sitzung.LiveAsync(Ct));
    }

    // Kleine Zahlen in Register 0 hat auch eine Wärmepumpe. Erst Typ und Leistung zusammen zählen.
    [Fact]
    public async Task Aehnliches_fremdes_Geraet_verdeckt_den_Deye_nicht()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var modbus = new DeyeAttrappe(false, new Dictionary<ushort, ushort> { [0] = 6 });

        await using (var sitzung = await Oeffne(Fund(DeyeAttrappe.Serie, true, true), null, logger, modbus))
        {
            Assert.Equal("lv-15", sitzung.Geraet.ModellId);
        }

        await using var nurFremd = await Oeffne(Fund(null, false, true), null, null, modbus);
        await Assert.ThrowsAsync<InvalidOperationException>(() => nurFremd.LiveAsync(Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fragt_nach_der_Seriennummer_wenn_502_nicht_hilft(bool fremd)
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var modbus = new DeyeAttrappe(false, Fremd);
        if (!fremd)
        {
            modbus.Sende = _ => [];
        }

        await Assert.ThrowsAsync<SeriennummerFehlt>(() => Oeffne(Fund(null, true, true), null, logger, modbus));
    }

    [Fact]
    public async Task Falsche_Seriennummer_bleibt_nicht_unbemerkt()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var modbus = new DeyeAttrappe(false, Fremd);

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Oeffne(Fund(null, true, true), 123, logger, modbus));
    }

    // Eine falsch gefundene Nummer muss sich korrigieren lassen.
    [Fact]
    public async Task Seriennummer_von_Hand_gilt_vor_der_gefundenen()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var sitzung = await Oeffne(Fund(123, true, false), DeyeAttrappe.Serie, logger, null);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
    }

    // Die Suche hat keinen offenen Port gesehen, der Installateur wählt die Verbindung selbst.
    [Theory]
    [InlineData(Verbindungsart.Solarman)]
    [InlineData(Verbindungsart.ModbusTcp)]
    public async Task Verbindungsart_von_Hand(Verbindungsart art)
    {
        await using var geraet = new DeyeAttrappe(art == Verbindungsart.Solarman, Beispiel.Lv15());
        var angaben = new Verbindungsangaben(LoggerSerie: DeyeAttrappe.Serie, Art: art);

        Assert.Equal(Zugang.Bereit, Sitzung.Pruefe(Fund(null, false, false), angaben));
        await using var sitzung = await OeffneMit(Fund(null, false, false), angaben, geraet, geraet);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
    }

    [Fact]
    public async Task Modell_von_Hand_wenn_das_Geraet_es_nicht_meldet()
    {
        await using var modbus = new DeyeAttrappe(false, OhneTyp());
        await using var sitzung = await OeffneMit(Fund(null, false, true), new(ModellId: "lv-15"), null, modbus);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
        Assert.True(sitzung.Geraet.ModellVonHand);
        var auslesung = await sitzung.LiesAsync(Ct);
        Assert.True(auslesung.Geraet.ModellVonHand);
        Assert.Equal(15, auslesung.Werte.Count);
        Assert.NotNull((await sitzung.LiveAsync(Ct)).SolarW);
    }

    // Auch mit Modell von Hand zählt zuerst, was sich selbst als Deye meldet.
    [Fact]
    public async Task Modell_von_Hand_verdeckt_den_erkannten_Deye_nicht()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        await using var modbus = new DeyeAttrappe(false, Fremd);
        await using var sitzung = await OeffneMit(Fund(null, true, true),
            new(LoggerSerie: DeyeAttrappe.Serie, ModellId: "lv-12"), logger, modbus);

        Assert.Equal("lv-15", sitzung.Geraet.ModellId);
        Assert.False(sitzung.Geraet.ModellVonHand);
    }

    private static Dictionary<ushort, ushort> OhneTyp()
    {
        var register = Beispiel.Lv15();
        register[0] = 0x0ABC;
        register[20] = 0;
        register[21] = 0;
        return register;
    }

    [Fact]
    public async Task Gesperrter_Logger() =>
        await Assert.ThrowsAsync<VerbindungsFehler>(() => Oeffne(Fund(1, false, false), null, null, null));

    private static Task<Sitzung> Oeffne(Fund fund, uint? serie, DeyeAttrappe? solarman, DeyeAttrappe? modbus) =>
        OeffneMit(fund, new Verbindungsangaben(LoggerSerie: serie), solarman, modbus);

    private static Task<Sitzung> OeffneMit(Fund fund, Verbindungsangaben angaben, DeyeAttrappe? solarman,
        DeyeAttrappe? modbus) =>
        Sitzung.OeffneAsync(fund, angaben, Ausleser, Ct,
            new Suchports(0, solarman?.Port ?? FreierPort(), modbus?.Port ?? FreierPort()),
            TimeSpan.FromMilliseconds(400));

    private static int FreierPort()
    {
        using var horcher = new TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        return ((IPEndPoint)horcher.LocalEndpoint).Port;
    }
}
