using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Attrappe;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class GeraeteinfoModellTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    private GeraeteinfoModell Oeffne(DeyeAttrappe geraet, bool bekannt = true, string seriennummer = "")
    {
        var anlage = _t.Oeffne(_t.Lege());
        anlage.Seriennummer = seriennummer;
        if (bekannt)
        {
            _t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        }

        return new GeraeteinfoModell(_t.Haupt, anlage, AuslesenModellTests.Zugang(modbus: geraet));
    }

    [Fact]
    public async Task Liest_beim_Oeffnen()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        using var m = Oeffne(geraet);

        await m.Lauf;

        Assert.True(m.HatWerte);
        Assert.False(m.Liest);
        Assert.Equal(("In Betrieb", "TEST000001", "15 kW"), (m.Zustand, m.Seriennummer, m.Leistung.Replace('\u00a0', ' ')));
        Assert.Equal("Keine Warnungen und keine Fehler", m.Meldungstitel);
        Assert.Contains(m.Gruppen, g => g.Titel == "Firmware" && g.Zeilen.Any(z => z.Wert == "2005-1128-1807"));
        Assert.Equal(6, m.Energie.Count);
        Assert.All(geraet.Anfragen, a => Assert.Equal(3, a[0]));
    }

    [Fact]
    public async Task Zeigt_Meldungen_und_zaehlt_sie()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        geraet.Register[557] = 4;
        geraet.Register[553] = 2;
        using var m = Oeffne(geraet);

        await m.Lauf;

        Assert.Equal("1 Fehler, 1 Warnung", m.Meldungstitel);
        Assert.Equal(["F35", "W01"], m.Meldungen.Select(x => x.Code));
        Assert.True(m.HatMeldungen);
    }

    [Fact]
    public async Task Nicht_gelesene_Meldungen_gelten_nicht_als_keine()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        geraet.Gesperrt.Add(551);
        using var m = Oeffne(geraet);

        await m.Lauf;

        Assert.Equal("Meldungen nicht gelesen", m.Meldungstitel);
        Assert.False(m.HatMeldungen);
    }

    [Theory]
    [InlineData(0, "stimmt mit dem Laptop überein", false)]
    [InlineData(-61, "geht 1 Std. 1 Min. nach", true)]
    [InlineData(7, "geht 7 Min. vor", true)]
    [InlineData(-2, "geht 2 Min. nach", false)]
    [InlineData(60 * 24 * 40, "geht mehr als einen Tag falsch", true)]
    public async Task Vergleicht_die_Uhr(int minuten, string text, bool warnt)
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        var zeit = _t.Haupt.Dienste.Jetzt.DateTime.AddMinutes(minuten);
        geraet.Register[62] = (ushort)(((zeit.Year - 2000) << 8) | zeit.Month);
        geraet.Register[63] = (ushort)((zeit.Day << 8) | zeit.Hour);
        geraet.Register[64] = (ushort)((zeit.Minute << 8) | zeit.Second);
        using var m = Oeffne(geraet);

        await m.Lauf;

        Assert.Equal(text, m.Uhrvergleich);
        Assert.Equal(warnt, m.UhrFalsch);
    }

    [Fact]
    public async Task Aktualisieren_und_letzter_Stand_bei_Ausfall()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        using var m = Oeffne(geraet);
        await m.Lauf;

        geraet.Register[500] = 4;
        await m.AktualisiereCommand.ExecuteAsync(null);
        Assert.Equal("Fehler", m.Zustand);

        geraet.Sende = _ => [null];
        await m.AktualisiereCommand.ExecuteAsync(null);
        Assert.True(m.HatWerte);
        Assert.Contains("nicht aktualisiert", m.Unterbruch);

        geraet.Sende = a => [a];
        await m.AktualisiereCommand.ExecuteAsync(null);
        Assert.Null(m.Unterbruch);
    }

    [Fact]
    public async Task Ohne_Antwort_Hilfe_und_neuer_Versuch()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo()) { Sende = _ => [null] };
        using var m = Oeffne(geraet);
        await m.Lauf;
        Assert.NotNull(m.Hilfe);
        Assert.False(m.HatWerte);

        geraet.Sende = a => [a];
        await m.AktualisiereCommand.ExecuteAsync(null);
        Assert.Null(m.Hilfe);
        Assert.True(m.HatWerte);
    }

    [Fact]
    public async Task Ohne_gespeicherte_Verbindung_wird_nichts_gefragt()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        using var m = Oeffne(geraet, bekannt: false);
        await m.Lauf;
        Assert.True(m.BrauchtVerbindung);
        Assert.Empty(geraet.Anfragen);
    }

    [Fact]
    public async Task Warnt_beim_falschen_Geraet()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        using var m = Oeffne(geraet, seriennummer: "TEST000002");
        await m.Lauf;
        Assert.Contains("TEST000002", m.Seriennummerwarnung);
    }

    [Fact]
    public async Task Verlassen_bricht_ab()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo()) { Sende = _ => [] };
        var m = Oeffne(geraet);
        m.Dispose();
        await m.Lauf.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Null(m.Hilfe);
        Assert.False(m.HatWerte);
    }
}

// Mit echtem Fenster.
public sealed class GeraeteinfoAnsichtTests
{
    private static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    [AvaloniaTheory]
    [InlineData(1360, 900, false)]
    [InlineData(1024, 640, true)]
    public async Task Zeigt_alles(int breite, int hoehe, bool fehler)
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        if (fehler)
        {
            (geraet.Register[553], geraet.Register[557], geraet.Register[500]) = (2, 4, 4);
        }

        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang(modbus: geraet));
        var anlage = t.Lege(Fuenfzehn);
        t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        t.Oeffne(anlage);
        t.Haupt.OeffneReiter(ReiterId.Geraeteinfo);
        var fenster = t.Zeige(breite, hoehe);
        var modell = (GeraeteinfoModell)t.Haupt.Inhalt!;
        await LeseansichtenTests.Bis(() => modell.HatWerte && !modell.Liest);

        var texte = fenster.Texte();
        Assert.Contains("2005-1128-1807", texte);
        Assert.Contains("12 345.6 kWh", texte);
        Assert.Equal(fehler, texte.Contains("F35"));
        LeseansichtenTests.Halte(fenster, fehler ? "geraeteinfo-fehler" : "geraeteinfo");
    }
}
