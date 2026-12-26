using WrAssistent.Kern;

namespace WrAssistent.Deye.Tests;

public class PrueferTests
{
    private const string Inbetriebnahme = "netzladung.strom.inbetriebnahme";

    private static readonly DeyeModul Modul = new();

    private static Eckdaten Niedervolt => Anlage("lv-12", "lv-5", 4);

    private static Eckdaten Hochvolt => Anlage("hv-30", "hv-5", 8);

    [Theory]
    [InlineData("signalinsel", "aus", Stufe.Sicherheit, "ein")]
    [InlineData("netzcode", "General Standard", Stufe.Sicherheit, "EN50549_1_Switzerland")]
    [InlineData("batterie.kapazitaet", "200", Stufe.Fehler, "400")]
    [InlineData("batterie.ladestrom", "250", Stufe.Fehler, "240")]
    [InlineData("batterie.ladestrom", "100", Stufe.Optimierung, "240")]
    [InlineData("batterie.entladestrom", "250", Stufe.Fehler, "240")]
    [InlineData("batterie.entladestrom", "100", Stufe.Optimierung, "240")]
    [InlineData("netzladung.strom.betrieb", "250", Stufe.Fehler, "240")]
    [InlineData("nutzungszeiten.soc", "30", Stufe.Optimierung, "12")]
    [InlineData("nutzungszeiten.soc", "11", Stufe.Fehler, "12")]
    [InlineData("batterie.schwach", "8", Stufe.Fehler, "10")]
    [InlineData("qu.q4", "43.6", Stufe.Fehler, "-43.6")]
    [InlineData("modbus.adresse", "00", Stufe.Optimierung, "01")]
    [InlineData("modbus.adresse", "0", Stufe.Optimierung, "01")]
    [InlineData("wochentage", "nicht alle ein", Stufe.Fehler, "alle ein")]
    [InlineData("nutzungszeiten.aktiv", "aus", Stufe.Fehler, "ein")]
    [InlineData("nutzungszeiten.netz", "Nicht alle ein", Stufe.Fehler, "alle ein")]
    [InlineData("arbeitsmodus", "Selling First", Stufe.Fehler, "Zero Export To CT")]
    [InlineData("arbeitsmodus", "Zero Export To Load", Stufe.Fehler, "Zero Export To CT")]
    [InlineData("netzladung.aktiv", "off", Stufe.Fehler, "ein")]
    [InlineData("batterie.aktivieren", "an", Stufe.Fehler, "aus")]
    [InlineData("netz.phase", "0/120/240", Stufe.Fehler, "0/240/120")]
    [InlineData("netz.spannung", "220/380 V", Stufe.Fehler, "230/400")]
    [InlineData("pf", "0.92", Stufe.Fehler, "1.000")]
    [InlineData("solar.max", "9000 Wp", Stufe.Fehler, "9800")]
    public void Stufen(string id, string ist, Stufe stufe, string soll)
    {
        var ergebnis = Pruefe(Niedervolt, (id, ist));

        var vorschlag = Assert.Single(ergebnis.Vorschlaege);
        Assert.Equal((id, stufe, ist, soll),
            (vorschlag.SollwertId, vorschlag.Stufe, vorschlag.Ist, vorschlag.Soll));
        Assert.DoesNotContain(id, ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("batterie.kapazitaet", "400 Ah")]
    [InlineData("batterie.ladestrom", " 240 A ")]
    [InlineData("batterie.typ", " lithium ")]
    [InlineData("batterie.aktivieren", "OFF")]
    [InlineData("netzladung.aktiv", "An")]
    [InlineData("netzsignal", "on")]
    [InlineData("batterie.schwach", "10 %")]
    [InlineData("arbeitsmodus", "zero export to ct")]
    [InlineData("wochentage", "Alle ein")]
    [InlineData("nutzungszeiten.netz", "alle an")]
    [InlineData("netzcode", " en50549 1 switzerland ")]
    [InlineData("netz.phase", "0 / 240 / 120")]
    [InlineData("netz.spannung", "230/400 V")]
    [InlineData("netz.spannung", "230V/400V")]
    [InlineData("netz.spannung", "230/400 Volt")]
    [InlineData("netz.spannung", "230 / 400 Vac")]
    [InlineData("nutzungszeiten.aktiv", "Ein")]
    [InlineData("pf", "1")]
    [InlineData("pf", "1,000")]
    [InlineData("qu.q1", "43,6")]
    [InlineData("qu.q4", "\u221243,6")]
    [InlineData("modbus.adresse", "1")]
    [InlineData("modbus.adresse", "02")]
    public void Richtige_Werte_sind_in_Ordnung(string id, string ist)
    {
        var ergebnis = Pruefe(Niedervolt, (id, ist));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.DoesNotContain(id, ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("11", "12", "batterie.schwach")]
    [InlineData("10", "11", "nutzungszeiten.soc")]
    public void Zu_wenig_Abstand(string schwach, string soc, string id)
    {
        var ergebnis = Pruefe(Niedervolt,
            ("batterie.schwach", schwach), ("nutzungszeiten.soc", soc));

        var vorschlag = Assert.Single(ergebnis.Vorschlaege);
        Assert.Equal((id, Stufe.Fehler), (vorschlag.SollwertId, vorschlag.Stufe));
        Assert.Contains("zwei Prozentpunkte", vorschlag.Grund);
    }

    [Fact]
    public void Abstand_mit_tatsaechlichen_Werten()
    {
        var ergebnis = Pruefe(Niedervolt,
            ("batterie.schwach", "29"), ("nutzungszeiten.soc", "30"));

        var schwach = ergebnis.Vorschlaege.Single(v => v.SollwertId == "batterie.schwach");
        var soc = ergebnis.Vorschlaege.Single(v => v.SollwertId == "nutzungszeiten.soc");
        Assert.Contains("zwei Prozentpunkte", schwach.Grund);
        Assert.Equal((Stufe.Fehler, Stufe.Optimierung), (schwach.Stufe, soc.Stufe));
    }

    [Theory]
    [InlineData("10", "12", false)]
    [InlineData("8", "12", false)]
    [InlineData("20", "12", true)]
    public void Abstand_nur_wenn_er_fehlt(string schwach, string soc, bool zuNah)
    {
        var ergebnis = Pruefe(Niedervolt,
            ("batterie.schwach", schwach), ("nutzungszeiten.soc", soc));

        Assert.Equal(zuNah,
            ergebnis.Vorschlaege.Any(v => v.Grund.Contains("zwei Prozentpunkte")));
    }

    [Theory]
    [InlineData("qu.q4", "43.6")]
    [InlineData("qu.q1", "-43.6")]
    public void Vorzeichen(string id, string ist)
    {
        var vorschlag = Assert.Single(Pruefe(Niedervolt, (id, ist)).Vorschlaege);

        Assert.Contains("Vorzeichen", vorschlag.Grund);
    }

    [Fact]
    public void Hochvolt_noch_auf_10_A()
    {
        var ergebnis = Pruefe(Hochvolt, ("netzladung.strom.betrieb", "10"));

        var vorschlag = Assert.Single(ergebnis.Vorschlaege);
        Assert.Equal(("netzladung.strom.betrieb", Stufe.Optimierung, "37"),
            (vorschlag.SollwertId, vorschlag.Stufe, vorschlag.Soll));
    }

    [Fact]
    public void Offener_Sollwert_wird_nicht_beurteilt()
    {
        var ergebnis = Pruefe(Anlage("lv-15", "lv-5", 4), ("batterie.ladestrom", "200"));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Contains("batterie.ladestrom", ergebnis.NichtGeprueft);
    }

    [Fact]
    public void Unbestaetigte_Kapazitaet_wird_nicht_beurteilt()
    {
        var ergebnis = Pruefe(Anlage("lv-12", "lv-16", 1), ("batterie.kapazitaet", "314"));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Contains("batterie.kapazitaet", ergebnis.NichtGeprueft);
    }

    [Fact]
    public void Fehlende_Eingabe_ist_nicht_gut()
    {
        var ist = Richtig(Niedervolt);
        ist.Remove("netzcode");

        var ergebnis = Modul.Pruefe(Niedervolt, ist);

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Equal(["netzcode"], ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("netzcode", "")]
    [InlineData("netzcode", "   ")]
    [InlineData("arbeitsmodus", null)]
    [InlineData("signalinsel", "vielleicht")]
    [InlineData("signalinsel", "ja")]
    [InlineData("batterie.ladestrom", "viel")]
    [InlineData("batterie.ladestrom", "-240")]
    [InlineData("batterie.kapazitaet", "1.234,5")]
    [InlineData("nutzungszeiten.soc", "120")]
    [InlineData("batterie.schwach", "-10")]
    [InlineData("wochentage", "ein")]
    [InlineData("nutzungszeiten.netz", "Mo bis Fr")]
    [InlineData("modbus.adresse", "1.5")]
    [InlineData("modbus.adresse", "248")]
    [InlineData("qu.q1", "?")]
    [InlineData("nutzungszeiten.aktiv", "vielleicht")]
    [InlineData("netz.spannung", "?")]
    [InlineData("netz.spannung", "400")]
    [InlineData("netz.spannung", "Drehstrom")]
    [InlineData("netz.phase", "-")]
    [InlineData("netz.phase", "a/b/c")]
    [InlineData("netzcode", "?")]
    [InlineData("netzcode", " - _ ")]
    [InlineData("batterie.kapazitaet", "1.000")]
    [InlineData("batterie.ladestrom", "1,000 A")]
    [InlineData("nutzungszeiten.soc", "1.000")]
    [InlineData("batterie.schwach", "1,000 %")]
    [InlineData("solar.max", "1.000 Wp")]
    [InlineData("modbus.adresse", "1.000")]
    [InlineData("qu.q1", "1.000")]
    public void Unlesbare_Eingabe_ist_nicht_gut(string id, string? ist)
    {
        var werte = Richtig(Niedervolt);
        werte[id] = ist!;

        var ergebnis = Modul.Pruefe(Niedervolt, werte);

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Equal([id], ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 4)]
    [InlineData("hv-30", "hv-5", 8)]
    public void Alles_richtig_ist_alles_geprueft(string modell, string batterie, int module)
    {
        var e = Anlage(modell, batterie, module);

        var ergebnis = Modul.Pruefe(e, Richtig(e));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Empty(ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 4)]
    [InlineData("lv-15", "lv-5", 4)]
    [InlineData("hv-20", "hv-5", 8)]
    public void Ohne_Eingaben_ist_nichts_geprueft(string modell, string batterie, int module)
    {
        var ergebnis = Modul.Pruefe(Anlage(modell, batterie, module),
            new Dictionary<string, string>());

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Equal(AlleZiele(), ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("gibtsnicht", "lv-5")]
    [InlineData("lv-12", "gibtsnicht")]
    [InlineData("lv-12", "hv-5")]
    [InlineData("hv-30", "lv-5")]
    public void Ohne_passende_Anlage_ist_nichts_geprueft(string modell, string batterie)
    {
        var ist = Richtig(Niedervolt);
        ist["signalinsel"] = "aus";
        ist["tippfehler"] = "1";

        var ergebnis = Modul.Pruefe(Anlage(modell, batterie, 4), ist);

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Equal([.. AlleZiele(), "tippfehler"], ergebnis.NichtGeprueft);
    }

    [Fact]
    public void Unbekannte_Ids_werden_genannt()
    {
        var ist = Richtig(Niedervolt);
        ist["Netzcode"] = "x";
        ist["gibtsnicht"] = "1";

        var ergebnis = Modul.Pruefe(Niedervolt, ist);

        Assert.Equal(["Netzcode", "gibtsnicht"], ergebnis.NichtGeprueft);
    }

    [Fact]
    public void Netzladung_bei_Inbetriebnahme_zaehlt_nicht()
    {
        var mit = Pruefe(Hochvolt, (Inbetriebnahme, "999"));

        Assert.Empty(mit.Vorschlaege);
        Assert.DoesNotContain(Inbetriebnahme, mit.NichtGeprueft);
        Assert.Contains("netzladung.strom.betrieb", mit.NichtGeprueft);
    }

    [Fact]
    public void Ohne_Solarleistung_nicht_geprueft()
    {
        var ergebnis = Pruefe(Niedervolt with { Wp = 0 }, ("solar.max", "0"));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Contains("solar.max", ergebnis.NichtGeprueft);
    }

    [Fact]
    public void Weiterer_Wechselrichter_wird_geprueft()
    {
        var e = Niedervolt with { WeitererWechselrichter = true };
        Assert.Empty(Modul.Pruefe(e, Richtig(e)).NichtGeprueft);
        Assert.Contains("mikro-inverter", Pruefe(e).NichtGeprueft);

        var vorschlag = Assert.Single(Pruefe(e, ("mikro-inverter", "aus")).Vorschlaege);

        Assert.Equal((Stufe.Fehler, "aus", "ein", "Gen Port Use > Gen Port Use > Micro Inv Input"),
            (vorschlag.Stufe, vorschlag.Ist, vorschlag.Soll, vorschlag.Menuepfad));
    }

    // Ein alter Wert zählt nicht mehr, wenn es den weiteren Wechselrichter nicht mehr gibt.
    [Fact]
    public void Ohne_weiteren_Wechselrichter_kein_Micro_Inv_Input()
    {
        var ergebnis = Pruefe(Niedervolt, ("mikro-inverter", "aus"));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.DoesNotContain("mikro-inverter", ergebnis.NichtGeprueft);
    }

    [Fact]
    public void Generator_bleibt_offen()
    {
        var e = Niedervolt with { Generator = true };

        var ergebnis = Modul.Pruefe(e, Richtig(e));

        Assert.Empty(ergebnis.Vorschlaege);
        Assert.Equal(["generator"], ergebnis.NichtGeprueft);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 4, false)]
    [InlineData("hv-30", "hv-5", 8, true)]
    public void Hochvolt_Satz_nur_bei_Hochvolt(string modell, string batterie, int module,
        bool hochvolt)
    {
        var vorschlag = Assert.Single(Pruefe(Anlage(modell, batterie, module),
            ("netzladung.strom.betrieb", "1")).Vorschlaege);

        Assert.Equal(hochvolt, vorschlag.Grund.Contains("Hochvolt"));
    }

    [Theory]
    [InlineData("batterie.ladestrom", false)]
    [InlineData("batterie.entladestrom", false)]
    [InlineData("netzladung.strom.betrieb", true)]
    public void Leistungsspitzen_nur_bei_Netzladung(string id, bool genannt)
    {
        var vorschlag = Assert.Single(Pruefe(Niedervolt, (id, "100")).Vorschlaege);

        Assert.Equal(genannt, vorschlag.Wirkung.Contains("Leistungsspitzen"));
    }

    [Fact]
    public void Sortiert_nach_Stufe()
    {
        var ergebnis = Pruefe(Niedervolt, ("batterie.ladestrom", "100"),
            ("batterie.kapazitaet", "200"), ("signalinsel", "aus"), ("modbus.adresse", "0"),
            ("netzcode", "General Standard"), ("wochentage", "nicht alle ein"));

        Assert.Equal(
            [Stufe.Sicherheit, Stufe.Sicherheit, Stufe.Fehler, Stufe.Fehler,
                Stufe.Optimierung, Stufe.Optimierung],
            ergebnis.Vorschlaege.Select(v => v.Stufe));
    }

    [Theory]
    [InlineData("lv-12", "lv-5", 4)]
    [InlineData("hv-30", "hv-5", 8)]
    public void Jeder_Vorschlag_ist_vollstaendig(string modell, string batterie, int module)
    {
        var e = Anlage(modell, batterie, module);
        foreach (var falsch in new[] { "1", "99" })
        {
            var ist = AlleZiele().ToDictionary(id => id, _ => falsch);
            foreach (var id in new[] { "batterie.typ", "arbeitsmodus", "netzcode", "netz.phase",
                "netz.spannung" })
            {
                ist[id] = "falsch";
            }

            foreach (var id in new[] { "batterie.aktivieren", "netzladung.aktiv", "netzsignal",
                "solarverkauf", "lastzuerst", "qu.aktiv", "signalinsel", "nutzungszeiten.aktiv" })
            {
                ist[id] = falsch == "1" ? "aus" : "ein";
            }

            ist["wochentage"] = ist["nutzungszeiten.netz"] = "nicht alle ein";

            var ergebnis = Modul.Pruefe(e, ist);

            Assert.NotEmpty(ergebnis.Vorschlaege);
            Assert.All(ergebnis.Vorschlaege, v =>
            {
                Assert.All(new[] { v.Ist, v.Soll, v.Grund, v.Wirkung, v.Menuepfad },
                    t => Assert.False(string.IsNullOrWhiteSpace(t)));
                Assert.Contains(" > ", v.Menuepfad);
            });
        }
    }

    [Fact]
    public void Menuepfad_aus_den_Schritten()
    {
        Assert.Equal("System Work Mode > Work Mode2 > Batt",
            Assert.Single(Pruefe(Niedervolt, ("nutzungszeiten.soc", "30")).Vorschlaege).Menuepfad);
        Assert.Equal("Battery Setting > Batt Set2 > A",
            Assert.Single(Pruefe(Niedervolt, ("netzladung.strom.betrieb", "1")).Vorschlaege)
                .Menuepfad);
    }

    [Theory]
    [InlineData("netzcode", "General Standard")]
    [InlineData("signalinsel", "aus")]
    public void Heikles_nur_am_Geraet(string id, string ist)
    {
        var vorschlag = Assert.Single(Pruefe(Niedervolt, (id, ist)).Vorschlaege);

        Assert.Contains("Installateur", vorschlag.Wirkung);
        Assert.Contains("am Gerät", vorschlag.Wirkung);
    }

    [Theory]
    [InlineData("\"version\": \"1.2\"", "\"version\": \"0.9\"", "pruefung", "0.9")]
    [InlineData("\"id\": \"wochentage\"", "\"id\": \"gibtsnicht\"", "gibtsnicht", "Regel")]
    [InlineData("\"vergleich\": \"alle-ein\"", "\"vergleich\": \"raten\"", "nutzungszeiten.netz", "raten")]
    [InlineData("\"stufe\": \"fehler\"", "\"stufe\": \"egal\"", "batterie.kapazitaet", "egal")]
    [InlineData("\"wirkung\":", "\"wirkungen\":", "batterie.kapazitaet", "wirkungen")]
    public void Fehlerhafte_Pruefdaten_werden_abgelehnt(string alt, string neu, string stelle,
        string meldung)
    {
        var json = Daten();
        var ab = json.IndexOf(alt, StringComparison.Ordinal);
        Assert.True(ab >= 0, alt);

        var fehler = Assert.Throws<RegelFehler>(
            () => Lade(json[..ab] + neu + json[(ab + alt.Length)..]));

        Assert.Equal(stelle, fehler.Id);
        Assert.Contains(meldung, fehler.Message);
    }

    [Fact]
    public void Fehlende_Pruefung_wird_abgelehnt()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(Daten())!;
        var pruefungen = json["pruefungen"]!.AsArray();
        pruefungen.Remove(pruefungen.Single(p => (string?)p!["id"] == "signalinsel"));

        var fehler = Assert.Throws<RegelFehler>(() => Lade(json.ToJsonString()));

        Assert.Equal("signalinsel", fehler.Id);
    }

    private static string Daten()
    {
        using var leser = new StreamReader(
            typeof(Pruefer).Assembly.GetManifestResourceStream("deye-pruefung.json")!);
        return leser.ReadToEnd();
    }

    private static void Lade(string json)
    {
        using var strom = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        Pruefleser.Lade(strom, Regelleser.LadeEingebettet());
    }

    private static List<string> AlleZiele() =>
        [.. Regelleser.LadeEingebettet().Regeln.Select(r => r.Id)
            .Where(id => id is not (Inbetriebnahme or "sperre" or "mikro-inverter"))];

    private static Dictionary<string, string> Richtig(Eckdaten e) =>
        Modul.Berechne(e).Werte.ToDictionary(w => w.Id, w => w.Wert!);

    private static Pruefergebnis Pruefe(Eckdaten e, params (string Id, string Ist)[] ist) =>
        Modul.Pruefe(e, ist.ToDictionary(i => i.Id, i => i.Ist));

    private static Eckdaten Anlage(string modell, string batterie, int module) =>
        new(modell, batterie, module, Wp: 9800, CosPhi: 0.92m,
            WeitererWechselrichter: false, Generator: false);
}
