using WrAssistent.DeyeLesen;
using WrAssistent.Kern;

namespace WrAssistent.DeyeSchreiben.Tests;

public class SchreibkarteTests
{
    private static readonly Schreibkarte Karte = Schreibkarte.Eingebettet;

    [Fact]
    public void Schranke_genau()
    {
        ushort[] erwartet = [102, 108, 109, 117, 128, 130, 145, 146,
            166, 167, 168, 169, 170, 171, 172, 173, 174, 175, 176, 177, 340];
        Assert.Equal(erwartet, Schreibschranke.Erlaubt.Order());
    }

    [Fact]
    public void Karte_bleibt_in_der_Schranke()
    {
        string[] nie = ["netzcode", "netz.phase", "netz.spannung", "pf", "qu.aktiv", "qu.q1", "qu.q4", "signalinsel",
            "modbus.adresse", "lastzuerst", "arbeitsmodus", "batterie.typ"];
        Assert.Equal(11, Karte.Register.Count);
        Assert.All(Karte.Register, e =>
        {
            Assert.All(Enumerable.Range(e.Start, e.Anzahl), r => Assert.Contains((ushort)r, Schreibschranke.Erlaubt));
            Assert.NotEmpty(e.Quellen);
            Assert.DoesNotContain(e.Id, nie);
            Assert.True(e.Max is null != e.Strom is null, e.Id);
        });
    }

    [Fact]
    public void Karte_passt_zur_Lesekarte() => Assert.All(Karte.Register, e =>
    {
        var lesen = Registerkarte.Eingebettet.Register.Single(l => l.Id == e.Id);
        Assert.Equal((lesen.Start, lesen.Anzahl), (e.Start, e.Anzahl));
    });

    [Fact]
    public void Freigaben_nur_fuer_bestaetigte_Leseregister() => Assert.All(Karte.Freigaben, f =>
    {
        Assert.NotEmpty(f.Beleg);
        Assert.All(f.SollwertIds, id =>
        {
            Assert.Contains(Karte.Register, e => e.Id == id);
            Assert.Equal(RegelStatus.Bestaetigt,
                Registerkarte.Eingebettet.Register.Single(l => l.Id == id).Bestaetigung(f.ModellId));
        });
    });

    // Bis zum Schreibtest am Gerät ist nichts frei.
    [Fact]
    public void Nur_lv15_und_nur_im_Test()
    {
        var freigabe = Assert.Single(Karte.Freigaben);
        Assert.Equal(("lv-15", Freigabestand.ImTest), (freigabe.ModellId, freigabe.Stand));
    }

    [Fact]
    public void Frei_ohne_Protokollversion_gibt_es_nicht() => Assert.Throws<InvalidDataException>(() =>
        new Modellfreigabe("lv-15", null, Freigabestand.Frei, ["batterie.schwach"], "Test"));

    [Fact]
    public void Batteriegrenzen_mit_Quelle() => Assert.Equal(
        [("SE-G5.1 Pro-B", "lv-5", 50, 50), ("SE-F16-A", "lv-16", 95, 157)],
        Karte.Batterien.Select(b => (b.Typenschild, b.BatterieId, b.LadenJeModulA, b.EntladenJeModulA)));

    [Theory]
    [InlineData("solarverkauf", "ein", 1)]
    [InlineData("solarverkauf", null, 7)]
    [InlineData("wochentage", "alle ein", 0x01FF)]
    [InlineData("batterie.schwach", "10", 10)]
    [InlineData("nutzungszeiten.soc", "12", 12, 12, 12, 12, 12, 12)]
    [InlineData("nutzungszeiten.soc", null, 12, 12, 20, 12, 12, 12)]
    public void Regelwert(string id, string? wert, params int[] roh) => Assert.Equal(wert,
        Schreibkarte.Eingebettet.Register.Single(e => e.Id == id).Regelwert([.. roh.Select(r => (ushort)r)]));
}
