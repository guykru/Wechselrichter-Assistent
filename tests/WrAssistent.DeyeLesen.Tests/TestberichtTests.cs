using WrAssistent.Deye;

namespace WrAssistent.DeyeLesen.Tests;

public class TestberichtTests
{
    private static readonly DateTimeOffset Zeit = new(2026, 12, 27, 14, 5, 0, TimeSpan.FromHours(1));

    private static string Bericht(Action<Dictionary<ushort, ushort>>? aendere = null)
    {
        var r = Beispiel.Lv15();
        aendere?.Invoke(r);
        var geraet = Geraeteerkennung.Erkenne(r, Regelleser.LadeEingebettet().Modelle);
        var werte = new Istwertleser(Registerkarte.Eingebettet).Deute(geraet, r);
        return Testbericht.Schreibe(new Auslesung(geraet, r, werte, []), Live.Deute(geraet, r),
            Registerkarte.Eingebettet, Zeit);
    }

    [Fact]
    public void Keine_Seriennummer_auch_nicht_als_Rohwert()
    {
        var bericht = Bericht();

        Assert.DoesNotContain("TEST000001", bericht);
        for (var register = 3; register <= 7; register++)
        {
            Assert.DoesNotContain($"\n{register} = ", bericht);
        }

        Assert.DoesNotContain("21573", bericht); // Register 3 als Zahl
        Assert.Contains("Seriennummer: ausgeblendet", bericht);
    }

    [Fact]
    public void Nennt_Werte_Rohwerte_und_Handarbeit()
    {
        var bericht = Bericht();

        Assert.Contains("27.12.2026 14:05", bericht);
        Assert.Contains("Modell: lv-15", bericht);
        Assert.Contains("batterie.ladestrom: 200 A | Display: ____", bericht);
        Assert.Contains("\n108 = 200\n", bericht);
        Assert.Contains("netzcode: von Hand prüfen", bericht);
        Assert.Contains("signalinsel: von Hand prüfen", bericht);
    }

    // Bei einem fremden Gerät ist unbekannt, wo seine Seriennummer steht.
    [Fact]
    public void Fremdes_Geraet_fast_ohne_Rohwerte()
    {
        var bericht = Bericht(r => (r[0], r[9]) = (0x0ABC, 31337));

        Assert.DoesNotContain("31337", bericht);
        Assert.Contains("\n0 = 2748\n", bericht);
    }

    [Fact]
    public void Uneinheitliche_Werte_stehen_mit_Hinweis_da() =>
        Assert.Contains("nutzungszeiten.soc: Verschieden eingestellt: 12, 30, 12, 12, 12, 12",
            Bericht(r => r[167] = 30));
}
