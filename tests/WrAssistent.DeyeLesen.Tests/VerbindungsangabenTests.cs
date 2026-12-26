using System.Net;
using WrAssistent.Deye;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen.Tests;

public class VerbindungsangabenTests
{
    private static readonly IPAddress Gefunden = IPAddress.Parse("192.168.1.10");
    private static readonly IPAddress VonHand = IPAddress.Parse("192.168.1.20");

    [Fact]
    public void Leere_Eingabe_ist_erlaubt()
    {
        var angaben = Verbindungsangaben.Lies("", " ", null, Verbindungsart.Automatisch, "", null, out var fehler);

        Assert.Empty(fehler);
        Assert.Equal(new Verbindungsangaben(), angaben);
    }

    [Fact]
    public void Eingaben_werden_gelesen()
    {
        var angaben = Verbindungsangaben.Lies(" 192.168.1.20 ", "4000000001", "2", Verbindungsart.Solarman,
            " DYDA_WiBLE_1.6 ", "lv-15", out var fehler);

        Assert.Empty(fehler);
        Assert.Equal(new Verbindungsangaben(VonHand, 4_000_000_001, 2, Verbindungsart.Solarman, "DYDA_WiBLE_1.6",
            "lv-15"), angaben);
    }

    [Theory]
    [InlineData("192.168.1", null, null, Angabe.IpAdresse)] // .NET läse das als 192.168.0.1
    [InlineData("192.168.1.300", null, null, Angabe.IpAdresse)]
    [InlineData("8.8.8.8", null, null, Angabe.IpAdresse)] // nur eigenes Netz
    [InlineData(null, "12a", null, Angabe.LoggerSeriennummer)]
    [InlineData(null, "0", null, Angabe.LoggerSeriennummer)]
    [InlineData(null, "99999999999", null, Angabe.LoggerSeriennummer)]
    [InlineData(null, null, "0", Angabe.ModbusAdresse)]
    [InlineData(null, null, "248", Angabe.ModbusAdresse)]
    public void Falsche_Eingabe_nennt_das_Feld(string? ip, string? serie, string? adresse, Angabe feld)
    {
        var angaben = Verbindungsangaben.Lies(ip, serie, adresse, Verbindungsart.Automatisch, null, null,
            out var fehler);

        Assert.Null(angaben);
        Assert.Equal(feld, Assert.Single(fehler).Key);
    }

    [Fact]
    public void Fund_wird_ergaenzt()
    {
        var fund = new Fund(Gefunden, 7, true, true);

        Assert.Null(new Verbindungsangaben().Ergaenze(null));
        Assert.Equal(fund, new Verbindungsangaben().Ergaenze(fund));
        Assert.Equal(new Fund(Gefunden, 9, true, true), new Verbindungsangaben(LoggerSerie: 9).Ergaenze(fund));
        Assert.Equal(new Fund(Gefunden, 7, true, false),
            new Verbindungsangaben(Art: Verbindungsart.Solarman).Ergaenze(fund));
        Assert.Equal(new Fund(Gefunden, 7, false, true),
            new Verbindungsangaben(Art: Verbindungsart.ModbusTcp).Ergaenze(fund));
    }

    // Seriennummer und Ports des gefundenen Loggers gelten nicht für eine andere Adresse.
    [Fact]
    public void Andere_Adresse_ist_ein_anderer_Logger() =>
        Assert.Equal(new Fund(VonHand, null, false, true),
            new Verbindungsangaben(VonHand, Art: Verbindungsart.ModbusTcp)
                .Ergaenze(new Fund(Gefunden, 7, true, true)));

    // Von Hand gewählt wird nur, was das Gerät nicht selbst widerlegt.
    [Theory]
    [InlineData(0x0ABC, 0, "lv-15", "lv-15", true)]
    [InlineData(0x0005, 0, "lv-15", "lv-15", true)]
    [InlineData(0x0006, 0, "lv-15", null, false)] // meldet Hochvolt
    [InlineData(0x0005, 100_000, "lv-15", null, false)] // meldet 10 kW
    [InlineData(0x0ABC, 0, "gibt-es-nicht", null, false)]
    [InlineData(0x0005, 150_000, "lv-12", "lv-15", false)] // erkannt geht vor
    public void Modell_von_Hand(int typ, int zehntelwatt, string gewaehlt, string? erwartet, bool vonHand)
    {
        var r = Beispiel.Lv15();
        r[0] = (ushort)typ;
        r[20] = (ushort)zehntelwatt;
        r[21] = (ushort)(zehntelwatt >> 16);

        var geraet = Geraeteerkennung.Erkenne(r, Regelleser.LadeEingebettet().Modelle, gewaehlt);

        Assert.Equal(erwartet, geraet.ModellId);
        Assert.Equal(vonHand, geraet.ModellVonHand);
        if (vonHand)
        {
            Assert.Equal(15, geraet.LeistungKw);
        }
    }
}
