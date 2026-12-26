using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen.Tests;

public class IstwertleserTests
{
    private static readonly Regelwerk Regeln = Regelleser.LadeEingebettet();
    private static readonly Istwertleser Leser = new(Registerkarte.Eingebettet);

    private static IReadOnlyList<Lesewert> Deute(Dictionary<ushort, ushort> r) =>
        Leser.Deute(Geraeteerkennung.Erkenne(r, Regeln.Modelle), r);

    private static Lesewert Einer(Dictionary<ushort, ushort> r, string id) => Deute(r).Single(w => w.SollwertId == id);

    [Fact]
    public void Deutet_alle_Werte()
    {
        var werte = Istwertleser.FuerPruefung(Deute(Beispiel.Lv15()));

        Assert.Equal(new Dictionary<string, string>
        {
            ["batterie.typ"] = "Lithium",
            ["batterie.kapazitaet"] = "400",
            ["batterie.ladestrom"] = "200",
            ["batterie.entladestrom"] = "210",
            ["batterie.schwach"] = "10",
            ["netzladung.strom.betrieb"] = "190",
            ["netzladung.aktiv"] = "ein",
            ["lastzuerst"] = "ein",
            ["arbeitsmodus"] = "Zero Export To CT",
            ["solarverkauf"] = "ein",
            ["wochentage"] = "alle ein",
            ["nutzungszeiten.soc"] = "12",
            ["nutzungszeiten.netz"] = "alle ein",
            ["solar.max"] = "14500",
            ["modbus.adresse"] = "01",
        }, werte);
    }

    [Fact]
    public void Verschiedene_Nutzungszeiten()
    {
        var r = Beispiel.Lv15();
        r[169] = 30;

        var wert = Einer(r, "nutzungszeiten.soc");

        Assert.Equal(Lesestand.Uneinheitlich, wert.Stand);
        Assert.Null(wert.Wert);
        Assert.Contains("12, 12, 12, 30, 12, 12", wert.Hinweis);
    }

    [Theory]
    [InlineData(146, 0xFE, "wochentage")] // Zeitplan insgesamt aus
    [InlineData(146, 0x7F, "wochentage")] // Sonntag fehlt
    [InlineData(174, 0, "nutzungszeiten.netz")]
    [InlineData(174, 2, "nutzungszeiten.netz")] // nur Generator
    public void Fehlender_Haken(int register, int roh, string id)
    {
        var r = Beispiel.Lv15();
        r[(ushort)register] = (ushort)roh;

        Assert.Equal("nicht alle ein", Einer(r, id).Wert);
    }

    [Theory]
    [InlineData(142, 7, "arbeitsmodus")]
    [InlineData(98, 0, "batterie.typ")]
    [InlineData(130, 2, "netzladung.aktiv")]
    public void Unbekannter_Rohwert(int register, int roh, string id)
    {
        var r = Beispiel.Lv15();
        r[(ushort)register] = (ushort)roh;

        var wert = Einer(r, id);

        Assert.Equal(Lesestand.NichtDeutbar, wert.Stand);
        Assert.Null(wert.Wert);
    }

    // Die oberen Bits von Register 141 haben eine andere Bedeutung.
    [Fact]
    public void Lastzuerst_beachtet_nur_seine_Bits()
    {
        var r = Beispiel.Lv15();
        r[141] = 0x29;
        Assert.Equal("ein", Einer(r, "lastzuerst").Wert);
    }

    [Theory]
    [InlineData(108, "batterie.ladestrom")]
    [InlineData(171, "nutzungszeiten.soc")]
    public void Fehlendes_Register(int register, string id)
    {
        var r = Beispiel.Lv15();
        r.Remove((ushort)register);

        var wert = Einer(r, id);

        Assert.Equal(Lesestand.NichtGelesen, wert.Stand);
        Assert.Null(wert.Wert);
        Assert.DoesNotContain(id, Istwertleser.FuerPruefung(Deute(r)).Keys);
    }

    // 0xFFFF steht bei Modbus-Geräten oft für «nicht vorhanden».
    [Theory]
    [InlineData(102, "batterie.kapazitaet")]
    [InlineData(146, "wochentage")]
    [InlineData(172, "nutzungszeiten.netz")]
    public void Nicht_belegtes_Register(int register, string id)
    {
        var r = Beispiel.Lv15();
        r[(ushort)register] = 0xFFFF;
        Assert.Equal(Lesestand.NichtDeutbar, Einer(r, id).Stand);
    }

    [Fact]
    public void Solar_max_Hochvolt_zaehlt_in_10_Watt()
    {
        var r = Beispiel.Lv15();
        r[0] = 0x0600;
        (r[20], r[21]) = (300000 & 0xFFFF, 300000 >> 16);
        r[340] = 3000;
        Assert.Equal("30000", Einer(r, "solar.max").Wert);
    }

    [Theory]
    [InlineData(0x0003, 150000)]
    [InlineData(0x0500, 100000)]
    public void Unbekanntes_Modell_deutet_nichts(int typ, int leistung)
    {
        var r = Beispiel.Lv15();
        r[0] = (ushort)typ;
        r[20] = (ushort)leistung;
        r[21] = (ushort)(leistung >> 16);
        Assert.Empty(Deute(r));
    }

    [Fact]
    public void Jeder_Sollwert_ist_abgedeckt()
    {
        var karte = Registerkarte.Eingebettet;
        string[] ids = [.. karte.Register.Select(e => e.Id), .. karte.VonHand];

        Assert.Equal(Regeln.Regeln.Where(r => !r.NurEinrichtung).Select(r => r.Id).Order(), ids.Order());
        Assert.Contains("netzcode", karte.VonHand);
        Assert.Contains("signalinsel", karte.VonHand);
    }

    // ha-solarman nennt 0 und 1, das Protokoll V100 von Deye 2 und 3. In beiden steht Bit 0 für Load First.
    [Theory]
    [InlineData(0, "aus")]
    [InlineData(1, "ein")]
    [InlineData(2, "aus")]
    [InlineData(3, "ein")]
    [InlineData(0x0107, "ein")]
    public void Last_zuerst_nach_beiden_Quellen(int roh, string erwartet)
    {
        var r = Beispiel.Lv15();
        r[141] = (ushort)roh;

        Assert.Equal(erwartet, Einer(r, "lastzuerst").Wert);
    }

    // Neuere Hochvolt-Firmware packt laut ha-solarman #1202 zwei Ladestände in ein Register. Statt eines
    // falschen Werts zeigt die App dann keinen.
    [Theory]
    [InlineData("nutzungszeiten.soc", 166)]
    [InlineData("batterie.schwach", 117)]
    public void Ueber_hundert_Prozent_ist_nicht_deutbar(string id, int register)
    {
        var r = Beispiel.Lv15();
        r[(ushort)register] = 50 << 8 | 20;

        var wert = Einer(r, id);

        Assert.Equal((Lesestand.NichtDeutbar, null), (wert.Stand, wert.Wert));
    }

    // Am Display verglichen wird immer an einem bestimmten Modell. Für die anderen beweist das nichts.
    [Theory]
    [InlineData("lv-15", RegelStatus.Bestaetigt)]
    [InlineData("lv-12", RegelStatus.Offen)]
    public void Bestaetigt_nur_fuer_das_verglichene_Modell(string modell, RegelStatus erwartet)
    {
        var eintrag = Registerkarte.Eingebettet.Register.Single(e => e.Id == "batterie.kapazitaet") with
        {
            BestaetigtFuer = new Dictionary<string, Quelle> { ["lv-15"] = new("Vergleich am Display", "Test") },
        };
        var leser = new Istwertleser(new Registerkarte("Test", [eintrag], []));

        var wert = Assert.Single(leser.Deute(new Geraet(Batterieart.Niedervolt, 15, modell, "", ""), Beispiel.Lv15()));

        Assert.Equal(erwartet, wert.Status);
    }

    [Fact]
    public void Jedes_Register_hat_eine_Quelle_und_ist_nur_am_15_kW_Geraet_bestaetigt() =>
        Assert.All(Registerkarte.Eingebettet.Register, e =>
        {
            Assert.NotEmpty(e.Quelle.Dokument);
            Assert.NotEmpty(e.Quelle.Stelle);
            // Ob das Gerät bei «lastzuerst» etwas Deutbares gemeldet hat, zeigt erst der Testbericht.
            Assert.All(Regeln.Modelle, m => Assert.Equal(m.Id == "lv-15" && e.Id != "lastzuerst" ? RegelStatus.Bestaetigt : RegelStatus.Offen,
                e.Bestaetigung(m.Id)));
        });
}
