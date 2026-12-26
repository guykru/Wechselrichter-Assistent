using WrAssistent.Deye;

namespace WrAssistent.DeyeLesen.Tests;

public class GeraeteinfoTests
{
    private static readonly Geraet Lv15 =
        Geraeteerkennung.Erkenne(Beispiel.Lv15(), Regelleser.LadeEingebettet().Modelle);

    private static readonly Geraet Hv30 = new(Kern.Batterieart.Hochvolt, 30, "hv-30", "", "");

    private static string? Wert(Geraeteinfo info, string gruppe, string name) =>
        info.Gruppen.Single(g => g.Titel == gruppe).Zeilen.SingleOrDefault(z => z.Name == name)?.Wert;

    private static Geraeteinfo Info(Action<Dictionary<ushort, ushort>>? aendere = null, Geraet? geraet = null)
    {
        var r = Beispiel.MitInfo();
        aendere?.Invoke(r);
        return Geraeteinfo.Deute(geraet ?? Lv15, r, []);
    }

    [Fact]
    public void Firmware_wie_am_Display()
    {
        var info = Info();
        Assert.Equal("2005-1128-1807", Wert(info, "Firmware", "MAIN"));
        Assert.Equal("1001-C047", Wert(info, "Firmware", "HMI"));
        Assert.Equal("1.5", Wert(info, "Firmware", "Protokoll"));
    }

    [Fact]
    public void Geraet_und_Zustand()
    {
        var info = Info();
        Assert.Equal("15 kW", Wert(info, "Gerät", "Nennleistung"));
        Assert.Equal("Niedervolt", Wert(info, "Gerät", "Batterieart"));
        Assert.Equal("2 MPPT", Wert(info, "Gerät", "Solareingänge"));
        Assert.Equal("3", Wert(info, "Gerät", "Phasen"));
        Assert.Equal(Betriebszustand.Normal, info.Zustand);
        Assert.Equal("ein", Wert(info, "Zustand", "Wechselrichter"));
        Assert.Equal("verbunden", Wert(info, "Zustand", "Netzrelais"));
        Assert.Equal("getrennt", Wert(info, "Zustand", "Generatorrelais"));
        Assert.Equal("41.5 °C", Wert(info, "Zustand", "Temperatur Kühlkörper"));
        Assert.Equal("52.0 °C", Wert(info, "Zustand", "Temperatur Leistungsteil"));
    }

    [Fact]
    public void Energie_heute_und_gesamt()
    {
        Assert.Equal(
            [
                new("Solarertrag", "31.4 kWh", "12 345.6 kWh"),
                new("Verbrauch", "18.2 kWh", "9 876.5 kWh"),
                new("Netzbezug", "2.1 kWh", "1 000.0 kWh"),
                new("Einspeisung", "9.9 kWh", "6 553.6 kWh"),
                new("Batterie geladen", "8.0 kWh", "2 000.0 kWh"),
                new("Batterie entladen", "7.5 kWh", "1 900.0 kWh"),
            ],
            Info().Energie);
    }

    [Theory]
    [InlineData(65536 - 4000, "40.0 A, lädt")]
    [InlineData(2500, "25.0 A, entlädt")]
    [InlineData(0, "0.0 A")]
    public void Batteriestrom_mit_Richtung(int roh, string erwartet) =>
        Assert.Equal(erwartet, Wert(Info(r => r[591] = (ushort)roh), "Batterie", "Strom"));

    [Fact]
    public void Batterie_und_BMS()
    {
        var info = Info();
        Assert.Equal("64 %", Wert(info, "Batterie", "Ladestand"));
        Assert.Equal("53.12 V", Wert(info, "Batterie", "Spannung"));
        Assert.Equal("21.5 °C", Wert(info, "Batterie", "Temperatur"));
        Assert.Equal("400 Ah", Wert(info, "Batterie", "Kapazität"));
        Assert.Equal("57.60 V", Wert(info, "Batterie", "BMS: Ladespannung"));
        Assert.Equal("200 A", Wert(info, "Batterie", "BMS: erlaubter Ladestrom"));
        Assert.Equal("240 A", Wert(info, "Batterie", "BMS: erlaubter Entladestrom"));
        Assert.Equal("keiner", Wert(info, "Batterie", "BMS: Alarm oder Fehler"));
        Assert.Equal("Alarm 2, Fehler 1",
            Wert(Info(r => (r[220], r[221]) = (2, 1)), "Batterie", "BMS: Alarm oder Fehler"));
    }

    // 0 A und 0 V hiesse, das BMS verbiete das Laden. Meldet sich keines, stehen dort nur Nullen.
    [Fact]
    public void Ohne_BMS_keine_BMS_Werte()
    {
        var info = Info(r =>
        {
            for (ushort a = 210; a < 225; a++)
            {
                r[a] = 0;
            }
        });
        Assert.DoesNotContain(info.Gruppen.Single(g => g.Titel == "Batterie").Zeilen, z => z.Name.StartsWith("BMS: "));
        Assert.Equal("meldet sich nicht", Wert(info, "Batterie", "BMS"));
    }

    [Fact]
    public void Hochvolt_hat_andere_Einheiten_und_zwei_Batterieanschluesse()
    {
        var info = Info(r =>
        {
            r[22] = 0x0403;
            r[587] = 5120;
            (r[591], r[594]) = (1000, 65536 - 500);
            r[210] = 5760;
            r[675] = 100;
            (r[682], r[683]) = (6000, 17);
        }, Hv30);
        Assert.Equal("512.0 V", Wert(info, "Batterie", "Spannung"));
        Assert.Equal("576.0 V", Wert(info, "Batterie", "BMS: Ladespannung"));
        Assert.Equal("10.0 A, entlädt", Wert(info, "Batterie", "Strom Anschluss 1"));
        Assert.Equal("5.0 A, lädt", Wert(info, "Batterie", "Strom Anschluss 2"));
        Assert.Equal("1000 W, 600.0 V, 1.7 A", Wert(info, "Solareingänge", "MPPT 4"));
    }

    [Fact]
    public void Solar_und_Netz()
    {
        var info = Info();
        Assert.Equal("5000 W, 650.0 V, 7.7 A", Wert(info, "Solareingänge", "MPPT 1"));
        Assert.Equal("4500 W, 640.0 V, 7.0 A", Wert(info, "Solareingänge", "MPPT 2"));
        Assert.Null(Wert(info, "Solareingänge", "MPPT 3"));
        Assert.Equal("231.0 V", Wert(info, "Netz", "Spannung L1"));
        Assert.Equal("232.0 V", Wert(info, "Netz", "Spannung L2"));
        Assert.Equal("229.5 V", Wert(info, "Netz", "Spannung L3"));
        Assert.Equal("50.01 Hz", Wert(info, "Netz", "Frequenz"));
    }

    [Fact]
    public void Uhr()
    {
        Assert.Equal(new DateTime(2026, 12, 27, 7, 5, 30), Info().Uhr);
        Assert.Null(Info(r => r[62] = 0).Uhr); // Monat 0 gibt es nicht
        Assert.Null(Info(r => r[63] = (30 << 8) | 25).Uhr);
        Assert.Null(Info(r => r.Remove(64)).Uhr);
    }

    [Fact]
    public void Unmoegliche_und_fehlende_Werte_heissen_nicht_gelesen()
    {
        var info = Info(r =>
        {
            r[540] = 0; // wären -100 °C
            r[541] = 0xFFFF;
            r[588] = 250;
            r[529] = 0xFFFF;
            (r[534], r[535]) = (0xFFFF, 0xFFFF);
            r.Remove(587);
            r.Remove(552);
            r.Remove(11);
            r.Remove(598);
        });
        Assert.Equal("nicht gelesen", Wert(info, "Zustand", "Temperatur Leistungsteil"));
        Assert.Equal("nicht gelesen", Wert(info, "Zustand", "Temperatur Kühlkörper"));
        Assert.Equal("nicht gelesen", Wert(info, "Zustand", "Netzrelais"));
        Assert.Equal("nicht gelesen", Wert(info, "Batterie", "Ladestand"));
        Assert.Equal("nicht gelesen", Wert(info, "Batterie", "Spannung"));
        Assert.Equal("nicht gelesen", Wert(info, "Firmware", "MAIN"));
        Assert.Equal("nicht gelesen", Wert(info, "Netz", "Spannung L1"));
        Assert.Equal(new Energiezeile("Solarertrag", "nicht gelesen", "nicht gelesen"), info.Energie[0]);
    }

    [Fact]
    public void Leere_Antwort_wirft_nicht()
    {
        var info = Geraeteinfo.Deute(Lv15, new Dictionary<ushort, ushort>(), []);
        Assert.Null(info.Meldungen);
        Assert.Null(info.Uhr);
        Assert.Equal(Betriebszustand.Unbekannt, info.Zustand);
    }

    [Fact]
    public void Ohne_Bits_keine_Meldungen() => Assert.Empty(Info().Meldungen!);

    // Fehlt ein Wort, darf die App nicht «keine Fehler» behaupten.
    [Theory]
    [InlineData(553)]
    [InlineData(558)]
    public void Fehlendes_Meldungswort_ist_nicht_keine_Meldung(int register) =>
        Assert.Null(Info(r => r.Remove((ushort)register)).Meldungen);

    [Theory]
    [InlineData(553, 1, "W01", "Lüfter", false)]
    [InlineData(553, 2, "W02", "Phasen", false)]
    [InlineData(553, 3, "Warnung, Bit 3", "Zähler", false)]
    [InlineData(554, 14, "Warnung, Bit 30", "Batterie", false)]
    [InlineData(553, 9, "Warnung, Bit 9", "nicht bekannt", false)]
    [InlineData(555, 6, "F07", "Batterie", true)]
    [InlineData(556, 7, "F24", "Isolation", true)]
    [InlineData(557, 2, "F35", "Netz", true)]
    [InlineData(558, 15, "F64", "Kühlkörper", true)]
    [InlineData(555, 1, "F02", "nicht bekannt", true)]
    public void Meldungen_im_Klartext(int register, int bit, string code, string enthaelt, bool fehler)
    {
        var meldung = Assert.Single(Info(r => r[(ushort)register] = (ushort)(1 << bit)).Meldungen!);
        Assert.Equal((code, fehler), (meldung.Code, meldung.Fehler));
        Assert.Contains(enthaelt, meldung.Text + " " + meldung.Hinweis);
    }

    [Fact]
    public void Fehler_vor_Warnungen() =>
        Assert.Equal(["F35", "F58", "W01"],
            Info(r => (r[553], r[557], r[558]) = (2, 4, 1 << 9)).Meldungen!.Select(m => m.Code));
}
