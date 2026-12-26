using WrAssistent.Deye;

namespace WrAssistent.DeyeLesen.Tests;

public class LiveTests
{
    private static readonly Geraet Lv15 =
        Geraeteerkennung.Erkenne(Beispiel.Lv15(), Regelleser.LadeEingebettet().Modelle);

    private static readonly Geraet Hv30 = new(Kern.Batterieart.Hochvolt, 30, "hv-30", "", "");

    private static Dictionary<ushort, ushort> Mittag() => new(Beispiel.Lv15())
    {
        [500] = 2,
        [588] = 64,
        [590] = 65536 - 4000, // lädt mit 4 kW
        [672] = 5000,
        [673] = 4500,
        [625] = 65536 - 3000, // speist 3 kW ein
        [690] = 0xFFFF,
        [653] = 2500,
        [636] = 5250,
    };

    [Fact]
    public void Niedervolt() =>
        Assert.Equal(new Livewerte(Betriebszustand.Normal, 9500, 64, -4000, -3000, 2500, 5250, 35),
            Live.Deute(Lv15, Mittag()));

    [Fact]
    public void Hochvolt_zaehlt_Solar_und_Batterie_in_10_Watt()
    {
        var r = Mittag();
        r[674] = 100;
        r[675] = 50;
        r[595] = 65536 - 1000; // zweite Batterie
        r[636] = 24000;
        var live = Live.Deute(Hv30, r);

        Assert.Equal(96500, live.SolarW);
        Assert.Equal(-50000, live.BatterieW);
        Assert.Equal(-3000, live.NetzW);
        Assert.Equal(80, live.AuslastungProzent);
    }

    // Über 32 767 W braucht es das hohe Wort.
    [Fact]
    public void Leistung_ueber_ein_Wort()
    {
        var r = Mittag();
        (r[636], r[694]) = (45000, 0);
        (r[625], r[690]) = (40000, 0);
        var live = Live.Deute(Hv30 with { LeistungKw = 50 }, r);

        Assert.Equal(45000, live.AbgabeW);
        Assert.Equal(40000, live.NetzW);
        Assert.Equal(90, live.AuslastungProzent);
    }

    // -500 W mit hohem Wort 0 sind 65 036 W, +500 W mit hohem Wort 0xFFFF sind -65 036 W. Beides kann nicht sein.
    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(50)]
    public void Unpassendes_hohes_Wort_ist_nicht_gelesen(int kw)
    {
        var geraet = Hv30 with { LeistungKw = kw };
        var r = Mittag();
        (r[625], r[690]) = (65536 - 500, 0);
        (r[653], r[659]) = (65536 - 500, 0);
        var live = Live.Deute(geraet, r);
        Assert.Null(live.NetzW);
        Assert.Null(live.HausW);

        (r[625], r[690]) = (500, 0xFFFF);
        Assert.Null(Live.Deute(geraet, r).NetzW);
    }

    // Was in ein Wort passt, gilt auch über der Nennleistung: Das Haus kann mehr brauchen, als das Gerät leistet.
    [Fact]
    public void Netz_und_Haus_duerfen_ueber_der_Nennleistung_liegen()
    {
        var r = Mittag();
        (r[625], r[690]) = (22000, 0);
        r[653] = 21000;
        var live = Live.Deute(Lv15, r);
        Assert.Equal((22000, 21000), (live.NetzW, live.HausW));
    }

    [Fact]
    public void Auslastung_zaehlt_auch_beim_Laden_aus_dem_Netz()
    {
        var r = Mittag();
        (r[636], r[694]) = (65536 - 7500, 0xFFFF);
        Assert.Equal(50, Live.Deute(Lv15, r).AuslastungProzent);
    }

    [Fact]
    public void Fehlende_Register_sind_null_und_nicht_0()
    {
        var r = Mittag();
        foreach (ushort a in new ushort[] { 500, 588, 590, 673, 625, 653, 636 })
        {
            r.Remove(a);
        }

        Assert.Equal(new Livewerte(Betriebszustand.Unbekannt, null, null, null, null, null, null, null),
            Live.Deute(Lv15, r));
    }

    [Fact]
    public void Unglaubwuerdige_Werte_sind_null()
    {
        var r = Mittag();
        r[588] = 250;
        r[694] = 0x1234;
        r[500] = 9;
        var live = Live.Deute(Lv15, r);

        Assert.Null(live.BatterieProzent);
        Assert.Null(live.AbgabeW);
        Assert.Null(live.AuslastungProzent);
        Assert.Equal(Betriebszustand.Unbekannt, live.Zustand);
    }

    [Fact]
    public void Nicht_belegte_Solareingaenge_sind_null()
    {
        var r = Mittag();
        r[673] = 0xFFFF;
        Assert.Null(Live.Deute(Lv15, r).SolarW);
    }

    // Mehr als das Doppelte der Nennleistung gibt kein Gerät ab.
    [Fact]
    public void Zu_hohe_Abgabe_ist_null()
    {
        var r = Mittag();
        r[636] = 31000;
        Assert.Null(Live.Deute(Lv15, r).AbgabeW);
    }
}
