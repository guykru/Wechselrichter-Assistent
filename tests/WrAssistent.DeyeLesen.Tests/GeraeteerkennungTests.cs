using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen.Tests;

public class GeraeteerkennungTests
{
    private static readonly IReadOnlyList<Modell> Modelle = Regelleser.LadeEingebettet().Modelle;

    [Theory]
    [InlineData(0x0005, 12000, Batterieart.Niedervolt, "lv-12")]
    [InlineData(0x0500, 15000, Batterieart.Niedervolt, "lv-15")]
    [InlineData(0x0006, 20000, Batterieart.Hochvolt, "hv-20")]
    [InlineData(0x0007, 20000, Batterieart.Hochvolt, "hv-20")]
    [InlineData(0x0600, 29900, Batterieart.Hochvolt, "hv-29.9")]
    [InlineData(0x0600, 29950, Batterieart.Hochvolt, null)]   // weder 29.9 noch 30
    [InlineData(0x0600, 30000, Batterieart.Hochvolt, "hv-30")]
    [InlineData(0x0008, 30000, Batterieart.Hochvolt, "hv-30")]
    [InlineData(0x0601, 50000, Batterieart.Hochvolt, "hv-50")]
    [InlineData(0x0500, 10000, Batterieart.Niedervolt, null)] // Leistung nicht unterstützt
    [InlineData(0x0500, 14900, Batterieart.Niedervolt, null)] // nicht aufrunden
    [InlineData(0x0500, 30000, Batterieart.Niedervolt, null)] // Leistung gibt es nur bei Hochvolt
    [InlineData(0x0003, 12000, null, null)]                   // einphasig
    [InlineData(0x0000, 12000, null, null)]
    public void Erkennt_Modell(int typ, int watt, Batterieart? art, string? modell)
    {
        var r = Beispiel.Lv15();
        r[0] = (ushort)typ;
        r[20] = (ushort)(watt * 10);
        r[21] = (ushort)((watt * 10) >> 16);

        var geraet = Geraeteerkennung.Erkenne(r, Modelle);

        Assert.Equal(art, geraet.Art);
        Assert.Equal(modell, geraet.ModellId);
        Assert.Equal(watt / 1000m, geraet.LeistungKw);
    }

    [Fact]
    public void Liest_Seriennummer_und_Firmware()
    {
        var geraet = Geraeteerkennung.Erkenne(Beispiel.Lv15(), Modelle);

        Assert.Equal("TEST000001", geraet.Seriennummer);
        Assert.Equal("Protokoll 1.5, Haupt 2005-1128, Kommunikation 0000-0000", geraet.Firmware);
    }

    [Fact]
    public void Keine_Register_kein_Geraet() =>
        Assert.Equal(new Geraet(null, null, null, "", ""),
            Geraeteerkennung.Erkenne(new Dictionary<ushort, ushort>(), Modelle));

    // Diese Codes führt ha-solarman deye_p3 als andere Gerätearten. Kein Modell von Hand macht daraus ein unterstütztes.
    [Theory]
    [InlineData(0x0002, "String-Wechselrichter")]
    [InlineData(0x0200, "String-Wechselrichter")]
    [InlineData(0x0003, "einphasiger Hybrid-Wechselrichter")]
    [InlineData(0x0300, "einphasiger Hybrid-Wechselrichter")]
    [InlineData(0x0004, "Mikrowechselrichter")]
    [InlineData(0x0400, "Mikrowechselrichter")]
    [InlineData(0x0103, "Inselwechselrichter")]
    [InlineData(0x0104, "Energiespeicher")]
    public void Andere_Geraeteart_bleibt_unbekannt_auch_mit_Modell_von_Hand(int typ, string name)
    {
        foreach (var leistung in new[] { 0, 150_000 })
        {
            var r = Beispiel.Lv15();
            r[0] = (ushort)typ;
            r[20] = (ushort)leistung;
            r[21] = (ushort)(leistung >> 16);

            var geraet = Geraeteerkennung.Erkenne(r, Modelle, "lv-15");

            Assert.Null(geraet.ModellId);
            Assert.False(geraet.ModellVonHand);
            Assert.Equal(name, geraet.AndereArt);
            var hilfe = Verbindungshilfe.Rate(new Verbindung.Fund(System.Net.IPAddress.Loopback, 7, false, true),
                new(ModellId: "lv-15"), geraet: geraet);
            Assert.Contains(name, hilfe.Meldung);
            Assert.DoesNotContain(hilfe.Tipps, t => t.Feld == Angabe.Modell);
        }
    }

    [Fact]
    public void Leistung_null_ist_unbekannt()
    {
        var r = Beispiel.Lv15();
        r[20] = r[21] = 0;
        Assert.Null(Geraeteerkennung.Erkenne(r, Modelle).LeistungKw);
    }
}
