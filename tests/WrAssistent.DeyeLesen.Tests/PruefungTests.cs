using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen.Tests;

// Die Naht zur Anlagenprüfung: Ausgelesene Texte müssen dort verstanden werden.
public class PruefungTests
{
    private static readonly DeyeModul Modul = new();

    private static readonly Eckdaten Anlage = new("lv-12", "lv-5", 4, 14500, 0.92m, false, false);

    private static Pruefergebnis Pruefe(Action<Dictionary<ushort, ushort>>? aendere = null)
    {
        var r = Beispiel.Lv15();
        (r[20], r[21]) = (120000 & 0xFFFF, 120000 >> 16);
        r[108] = r[109] = r[128] = 240;
        aendere?.Invoke(r);
        var geraet = Geraeteerkennung.Erkenne(r, Modul.Modelle);
        var werte = new Istwertleser(Registerkarte.Eingebettet).Deute(geraet, r);
        return Modul.Pruefe(Anlage, Istwertleser.FuerPruefung(werte));
    }

    [Fact]
    public void Richtig_eingestelltes_Geraet_ergibt_keinen_Vorschlag()
    {
        var ergebnis = Pruefe();

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Contains("netzcode", ergebnis.NichtGeprueft);
        Assert.Contains("signalinsel", ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData(142, 1, "arbeitsmodus")]
    [InlineData(142, 0, "arbeitsmodus")]
    [InlineData(146, 0x7F, "wochentage")]
    [InlineData(173, 0, "nutzungszeiten.netz")]
    [InlineData(145, 0, "solarverkauf")]
    [InlineData(130, 0, "netzladung.aktiv")]
    [InlineData(102, 200, "batterie.kapazitaet")]
    [InlineData(108, 100, "batterie.ladestrom")]
    [InlineData(117, 11, "batterie.schwach")]
    public void Abweichung_wird_gemeldet(int register, int roh, string id) =>
        Assert.Contains(Pruefe(r => r[(ushort)register] = (ushort)roh).Vorschlaege, v => v.SollwertId == id);

    [Fact]
    public void Verschiedene_Nutzungszeiten_gelten_nicht_als_geprueft() =>
        Assert.Contains("nutzungszeiten.soc", Pruefe(r => r[168] = 30).NichtGeprueft);
}
