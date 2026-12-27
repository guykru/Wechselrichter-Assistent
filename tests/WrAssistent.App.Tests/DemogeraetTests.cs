using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class DemogeraetTests
{
    private static readonly DeyeModul Modul = new();

    private static readonly Ausleser Leser = new(Registerkarte.Eingebettet, Modul.Modelle);

    private static CancellationToken Ende => TestContext.Current.CancellationToken;

    private static Demogeraet Geraet(Eckdaten e, Anlagenart art = Anlagenart.Neu, string serie = "") =>
        new(Modul, e, art, serie, new Testuhr());

    public static TheoryData<string, string> Modelle() =>
        [.. Modul.Modelle.Select(m => (m.Id, Modul.Batterien.First(b => b.Art == m.Art).Id))];

    // Was das simulierte Gerät liefert, geht durch dieselbe Deutung wie bei einem echten.
    [Theory]
    [MemberData(nameof(Modelle))]
    public async Task Jedes_Modell_ist_nach_den_Regeln_eingestellt(string modell, string batterie)
    {
        var e = new Eckdaten(modell, batterie, 4, 9600, 0.92m, false, false);
        await using var geraet = Geraet(e);

        var auslesung = await Leser.LiesAsync(geraet, Ende);

        Assert.Equal(modell, auslesung.Geraet.ModellId);
        Assert.Empty(auslesung.Fehler);
        var soll = Modul.Berechne(e).Werte.ToDictionary(w => w.Id, w => w.Wert);
        Assert.All(auslesung.Werte, w => Assert.Equal((w.SollwertId, soll[w.SollwertId]), (w.SollwertId, w.Wert)));
    }

    [Fact]
    public async Task Eine_bestehende_Anlage_weicht_ab()
    {
        await using var geraet = Geraet(Testumgebung.Zwoelf, Anlagenart.Bestand);

        var auslesung = await Leser.LiesAsync(geraet, Ende);

        var pruefung = Modul.Pruefe(Testumgebung.Zwoelf, Istwertleser.FuerPruefung(auslesung.Werte));
        Assert.Equal(["arbeitsmodus", "batterie.schwach", "netzladung.aktiv"],
            pruefung.Vorschlaege.Select(v => v.SollwertId).Order());
    }

    [Theory]
    [MemberData(nameof(Modelle))]
    public async Task Live_und_Geraeteinfo_gehen_auf(string modell, string batterie)
    {
        var e = new Eckdaten(modell, batterie, 4, 9600, null, false, false);
        await using var geraet = Geraet(e);
        var erkannt = await Leser.ErkenneAsync(geraet, Ende);

        var live = await Leser.LiveAsync(geraet, erkannt, Ende);
        var info = await Leser.InfoAsync(geraet, erkannt, Ende);

        Assert.Equal(Betriebszustand.Normal, live.Zustand);
        // Was vom Dach, aus der Batterie und aus dem Netz kommt, braucht das Haus.
        Assert.InRange((live.SolarW + live.BatterieW + live.NetzW - live.HausW)!.Value, -10, 10);
        Assert.InRange(live.SolarW!.Value, 1000, (int)(erkannt.LeistungKw!.Value * 1000));
        Assert.Empty(info.Fehler);
        Assert.Empty(info.Meldungen!);
        // Ist der Strom in den Regeln offen, erfindet auch das simulierte Gerät keinen.
        var ohneStrom = Modul.Berechne(e).Werte.Single(w => w.Id == "batterie.ladestrom").Wert is null;
        Assert.Equal(ohneStrom ? ["BMS: erlaubter Ladestrom", "BMS: erlaubter Entladestrom"] : [],
            info.Gruppen.SelectMany(g => g.Zeilen).Where(z => z.Wert == Geraeteinfo.NichtGelesen).Select(z => z.Name));
        Assert.Equal(new Testuhr().GetLocalNow().DateTime, info.Uhr!.Value, TimeSpan.FromSeconds(1));
    }

    // Noch nichts gewählt oder ein fremdes Modell: Die Suche findet trotzdem ein Gerät zum Ausprobieren.
    [Theory]
    [InlineData("")]
    [InlineData(AnlageModell.AnderesModell)]
    public async Task Ohne_Modell_meldet_sich_ein_Beispielgeraet(string modell)
    {
        await using var geraet = Geraet(Auswahl.Leer with { ModellId = modell });

        Assert.NotNull((await Leser.ErkenneAsync(geraet, Ende)).ModellId);
    }

    [Theory]
    [InlineData("TEST000042", "TEST000042")]
    [InlineData("", "TEST000001")]
    [InlineData("zu kurz", "TEST000001")]
    public async Task Nennt_die_Seriennummer_der_Anlage(string anlage, string erwartet)
    {
        await using var geraet = Geraet(Testumgebung.Zwoelf, serie: anlage);

        Assert.Equal(erwartet, (await Leser.ErkenneAsync(geraet, Ende)).Seriennummer);
    }
}
