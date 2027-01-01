using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.Deye.Tests;

public class RechnerTests
{
    private static readonly DeyeModul Modul = new();

    [Theory]
    [InlineData("lv-12", "lv-5", 2, "200", "100", RegelStatus.Bestaetigt)]
    [InlineData("lv-12", "lv-5", 4, "400", "240", RegelStatus.Bestaetigt)]
    [InlineData("lv-12", "lv-5", 3, "300", null, RegelStatus.Offen)]
    [InlineData("lv-12", "lv-16", 1, "314", null, RegelStatus.Offen)]
    [InlineData("lv-15", "lv-5", 4, "400", null, RegelStatus.Offen)]
    [InlineData("hv-20", "hv-5", 8, "100", null, RegelStatus.Offen)]
    [InlineData("hv-29.9", "hv-5", 8, "100", null, RegelStatus.Offen)] // 37 A gelten laut PDF für 30 kW
    [InlineData("hv-30", "hv-5", 8, "100", "37", RegelStatus.Bestaetigt)]
    [InlineData("hv-50", "hv-5", 12, "100", "50", RegelStatus.Bestaetigt)]
    public void Ladestrom_aus_Tabelle(string modell, string batterie, int module,
        string kapazitaet, string? strom, RegelStatus status)
    {
        var satz = Rechne(modell, batterie, module);

        Assert.Equal(kapazitaet, Wert(satz, "batterie.kapazitaet").Wert);
        foreach (var id in new[] { "batterie.ladestrom", "batterie.entladestrom" })
        {
            Assert.Equal((strom, status), (Wert(satz, id).Wert, Wert(satz, id).Status));
        }

        Assert.Equal(strom is null, satz.Hinweise.Any(h => h.Code == "LADESTROM_OFFEN"));
    }

    [Fact]
    public void Vier_Module_zeigen_Widerspruch()
    {
        var satz = Rechne("lv-12", "lv-5", 4);

        var hinweis = Assert.Single(satz.Hinweise, h => h.Code == "STROM_UEBER_EMPFEHLUNG");
        Assert.Contains("Deye empfiehlt 0.5 C, also 200 A", hinweis.Text);
        Assert.Contains("240 A (Antwort 4)", hinweis.Text);
        Assert.Equal(new Quelle("Antwort", "4"), Wert(satz, "batterie.ladestrom").Quelle);
        Assert.Equal(new Quelle("Antwort", "4"), Wert(satz, "batterie.entladestrom").Quelle);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 2)]
    [InlineData("hv-30", "hv-5", 8)]
    [InlineData("hv-50", "hv-5", 12)]
    public void Bis_zur_Empfehlung_kein_Widerspruch(string modell, string batterie, int module)
    {
        Assert.DoesNotContain(Rechne(modell, batterie, module).Hinweise,
            h => h.Code == "STROM_UEBER_EMPFEHLUNG");
    }

    [Fact]
    public void Netzladung_Hochvolt()
    {
        var satz = Rechne("hv-30", "hv-5", 8);

        Assert.Equal("10", Wert(satz, "netzladung.strom.inbetriebnahme").Wert);
        Assert.Equal("37", Wert(satz, "netzladung.strom.betrieb").Wert);
        Assert.Equal("A", Wert(satz, "netzladung.strom.betrieb").Einheit);
    }

    [Fact]
    public void Netzladung_Niedervolt_folgt_dem_Ladestrom()
    {
        var satz = Rechne("lv-12", "lv-5", 4);

        foreach (var id in new[] { "netzladung.strom.inbetriebnahme", "netzladung.strom.betrieb" })
        {
            var wert = Wert(satz, id);
            Assert.Equal(("240", RegelStatus.Bestaetigt, new Quelle("Antwort", "4")),
                (wert.Wert, wert.Status, wert.Quelle));
        }
    }

    [Theory]
    [InlineData(0.5, 400, 280, 200)]
    [InlineData(0.5, 628, 280, 280)]
    [InlineData(0.5, 314, 240, 157)]
    [InlineData(0.5, 101, 240, 50)]
    public void StromNachFormel(double cRate, int kapazitaet, int max, int erwartet)
    {
        Assert.Equal(erwartet, Rechner.StromNachFormel((decimal)cRate, kapazitaet, max));
    }

    [Fact]
    public void StromNachFormel_laeuft_nicht_ueber()
    {
        Assert.Equal(280, Rechner.StromNachFormel(decimal.MaxValue, int.MaxValue, 280));
    }

    [Theory]
    [InlineData(0, 400, 280)]
    [InlineData(-0.5, 400, 280)]
    [InlineData(0.5, 0, 280)]
    [InlineData(0.5, 400, 0)]
    public void StromNachFormel_prueft_die_Argumente(double cRate, int kapazitaet, int max)
    {
        Assert.ThrowsAny<ArgumentException>(
            () => Rechner.StromNachFormel((decimal)cRate, kapazitaet, max));
    }

    [Theory]
    [InlineData("gibtsnicht", "lv-5", "MODELL_UNBEKANNT")]
    [InlineData("lv-12", "gibtsnicht", "BATTERIE_UNBEKANNT")]
    public void Unbekanntes_Modell(string modell, string batterie, string code)
    {
        var satz = Rechne(modell, batterie, 2);

        Assert.Empty(satz.Werte);
        Assert.Equal(code, Assert.Single(satz.Hinweise).Code);
        Assert.Equal("1.2", satz.Regelversion);
    }

    [Fact]
    public void Batterie_passt_nicht_zum_Modell()
    {
        var satz = Rechne("hv-30", "lv-5", 2);

        Assert.Empty(satz.Werte);
        Assert.Equal("BATTERIE_PASST_NICHT", Assert.Single(satz.Hinweise).Code);
    }

    [Fact]
    public void Generator_warnt()
    {
        var satz = Modul.Berechne(Eckdaten("lv-12", "lv-5", 2) with { Generator = true });

        Assert.Equal("GENERATOR_NICHT_ABGEDECKT", Assert.Single(satz.Hinweise).Code);
    }

    [Fact]
    public void Netzsignal_ohne_Generator_zeigt_Widerspruch()
    {
        var satz = Rechne("lv-12", "lv-5", 2);

        Assert.Equal("ein", Wert(satz, "netzsignal").Wert);
        var hinweis = Assert.Single(satz.Hinweise);
        Assert.Equal(("NETZSIGNAL_OHNE_GENERATOR",
            "Laut Deye-Handbuch steuert Grid Signal einen Generator. Antwort 14 sagt ein."),
            (hinweis.Code, hinweis.Text));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void Null_Module_wird_abgelehnt(int module)
    {
        Assert.Throws<ArgumentException>(() => Rechne("lv-12", "lv-5", module));
    }

    [Fact]
    public void Negative_Wp_wird_abgelehnt()
    {
        Assert.Throws<ArgumentException>(
            () => Modul.Berechne(Eckdaten("lv-12", "lv-5", 2) with { Wp = -1 }));
    }

    [Fact]
    public void Sehr_viele_Module_laufen_nicht_ueber()
    {
        var satz = Rechne("lv-12", "lv-16", int.MaxValue);

        Assert.Equal((314L * int.MaxValue).ToString(CultureInfo.InvariantCulture),
            Wert(satz, "batterie.kapazitaet").Wert);
    }

    [Theory]
    [InlineData("0.90", "49", "-49")]
    [InlineData("0.92", "43.6", "-43.6")]
    [InlineData("0.920", "43.6", "-43.6")]
    [InlineData("0.95", "33", "-33")]
    [InlineData(null, null, null)]
    [InlineData("0.91", null, null)]
    public void CosPhi(string? cosPhi, string? q1, string? q4)
    {
        decimal? angabe = cosPhi is null ? null : decimal.Parse(cosPhi, CultureInfo.InvariantCulture);

        var satz = Modul.Berechne(Eckdaten("lv-12", "lv-5", 2) with { CosPhi = angabe });

        var status = q1 is null ? RegelStatus.Offen : RegelStatus.Bestaetigt;
        Assert.Equal((q1, status), (Wert(satz, "qu.q1").Wert, Wert(satz, "qu.q1").Status));
        Assert.Equal((q4, status), (Wert(satz, "qu.q4").Wert, Wert(satz, "qu.q4").Status));
    }

    [Fact]
    public void Jede_Regel_ergibt_einen_Sollwert()
    {
        var satz = Modul.Berechne(Eckdaten("hv-20", "hv-5", 8) with { WeitererWechselrichter = true }).FuerEinrichtung();

        Assert.Equal(Regelleser.LadeEingebettet().Regeln.Select(r => r.Id),
            satz.Werte.Select(w => w.Id));
        Assert.All(satz.Werte, w => Assert.False(string.IsNullOrWhiteSpace(w.Quelle.Dokument)));
    }

    [Fact]
    public void Sperre_gilt_nur_fuer_die_Einrichtung()
    {
        var satz = Rechne("lv-12", "lv-5", 4);

        var sperre = Assert.Single(satz.NurEinrichtung);
        Assert.Equal(("sperre", "aus", RegelStatus.Bestaetigt, new Quelle("PDF", "S. 1")),
            (sperre.Id, sperre.Wert, sperre.Status, sperre.Quelle));
        Assert.DoesNotContain(satz.Werte, w => w.Id == "sperre");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mikro_Inverter_nur_bei_weiterem_Wechselrichter(bool weiterer)
    {
        var satz = Modul.Berechne(Eckdaten("lv-12", "lv-5", 4) with { WeitererWechselrichter = weiterer });

        Assert.Equal(weiterer ? [("ein", RegelStatus.Bestaetigt, new Quelle("PDF", "S. 8"))] : [],
            satz.Werte.Where(w => w.Id == "mikro-inverter").Select(w => (w.Wert, w.Status, w.Quelle)));
    }

    [Fact]
    public void Offene_Batterie_macht_den_Wert_offen()
    {
        var kapazitaet = Wert(Rechne("lv-12", "lv-16", 2), "batterie.kapazitaet");

        Assert.Equal(("628", RegelStatus.Offen, new Quelle("Datenblatt", "SE-F16"), "2 × 314 Ah"),
            (kapazitaet.Wert, kapazitaet.Status, kapazitaet.Quelle, kapazitaet.Formel));
    }

    [Fact]
    public void Formel_steht_nur_bei_berechneten_Werten()
    {
        var satz = Rechne("lv-12", "lv-5", 4);

        Assert.Equal("4 × 100 Ah", Wert(satz, "batterie.kapazitaet").Formel);
        Assert.Equal("Wp aus den Eckdaten", Wert(satz, "solar.max").Formel);
        Assert.Equal("9800", Wert(satz, "solar.max").Wert);
        Assert.Null(Wert(satz, "batterie.ladestrom").Formel);
        Assert.Null(Wert(satz, "arbeitsmodus").Formel);
    }

    [Fact]
    public void Offene_Regel_bleibt_offen()
    {
        var werk = Regelleser.LadeEingebettet();
        var offen = werk with
        {
            Regeln = [.. werk.Regeln.Select(r => r.Id is "netzladung.strom.betrieb" or "arbeitsmodus"
                ? r with { Status = RegelStatus.Offen }
                : r)],
        };

        var satz = new DeyeModul(offen).Berechne(Eckdaten("lv-12", "lv-5", 2));

        Assert.Equal(RegelStatus.Offen, Wert(satz, "arbeitsmodus").Status);
        Assert.Equal(RegelStatus.Offen, Wert(satz, "netzladung.strom.betrieb").Status);
        Assert.Equal(RegelStatus.Bestaetigt, Wert(satz, "batterie.ladestrom").Status);
    }

    [Fact]
    public void Modul_liefert_Modelle_und_Batterien()
    {
        IHerstellerModul modul = Modul;

        Assert.Equal("1.2", modul.Regelversion);
        Assert.Equal(6, modul.Modelle.Count);
        Assert.Equal(3, modul.Batterien.Count);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 3, "batterie.ladestrom", "240", "150")]
    [InlineData("lv-12", "lv-5", 3, "batterie.entladestrom", "150.5", "150")]
    [InlineData("lv-12", "lv-16", 1, "netzladung.strom.betrieb", "200", "157")]
    [InlineData("lv-15", "lv-5", 4, "netzladung.strom.inbetriebnahme", "280", "200")]
    public void Eingetippter_Strom_ueber_der_Empfehlung_gibt_Hinweis(string modell, string batterie, int module,
        string id, string wert, string empfohlen)
    {
        var hinweis = Modul.PruefeEingabe(Eckdaten(modell, batterie, module), id, wert);

        Assert.Equal("STROM_UEBER_EMPFEHLUNG", hinweis?.Code);
        Assert.Contains($"Deye empfiehlt 0.5 C, also {empfohlen} A", hinweis!.Text);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 3, "batterie.ladestrom", "150")]
    [InlineData("lv-12", "lv-5", 3, "batterie.ladestrom", "abc")]
    [InlineData("lv-12", "lv-5", 3, "batterie.schwach", "100")]
    [InlineData("lv-12", "gibt-es-nicht", 3, "batterie.ladestrom", "240")]
    [InlineData("hv-30", "hv-5", 8, "batterie.ladestrom", "50")]
    public void Eingabe_ohne_Hinweis(string modell, string batterie, int module, string id, string wert) =>
        Assert.Null(Modul.PruefeEingabe(Eckdaten(modell, batterie, module), id, wert));

    private static Eckdaten Eckdaten(string modell, string batterie, int module) =>
        new(modell, batterie, module, Wp: 9800, CosPhi: 0.92m,
            WeitererWechselrichter: false, Generator: false);

    private static Sollwertsatz Rechne(string modell, string batterie, int module) =>
        Modul.Berechne(Eckdaten(modell, batterie, module));

    private static Sollwert Wert(Sollwertsatz satz, string id) =>
        satz.Werte.Single(w => w.Id == id);
}
