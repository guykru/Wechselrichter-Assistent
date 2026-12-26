using System.Text;
using System.Text.Json.Nodes;
using WrAssistent.Kern;

namespace WrAssistent.Deye.Tests;

public class RegelleserTests
{
    [Fact]
    public void Eingebettete_Regeln_laden()
    {
        var werk = Regelleser.LadeEingebettet();

        Assert.Equal("1.2", werk.Version);
        Assert.Equal(6, werk.Modelle.Count);
        Assert.Equal(3, werk.Batterien.Count);
    }

    [Fact]
    public void Modelle_entsprechen_den_Vorgaben()
    {
        var ist = Regelleser.LadeEingebettet().Modelle
            .Select(m => (m.Id, m.LeistungKw, m.Art, m.GeraeteMaxA, Text(m.Quelle), m.Status));

        const Batterieart nv = Batterieart.Niedervolt;
        const Batterieart hv = Batterieart.Hochvolt;
        const string stelle = " maximaler Lade- und Entladestrom";
        const string nv12 = "Handbuch SUN-(3-12)K-SG05LP3-EU-SM2, englisch" + stelle;
        const string nv15 = "Handbuch der Niedervoltreihe 14 bis 20 kW, englisch" + stelle;
        const string hv20 = "Datenblatt der Hochvoltreihe, 20 kW" + stelle;
        const string hv3050 = "Handbuch SUN-29.9-50K-SG01HP3-EU-BM4, englisch" + stelle;
        const RegelStatus ok = RegelStatus.Bestaetigt;
        Assert.Equal(
            [
                ("lv-12", 12m, nv, 240, nv12, ok),
                ("lv-15", 15, nv, 280, nv15, ok),
                ("hv-20", 20, hv, 50, hv20, ok),
                ("hv-29.9", 29.9m, hv, 50, hv3050, ok),
                ("hv-30", 30, hv, 50, hv3050, ok),
                ("hv-50", 50, hv, 50, hv3050, ok),
            ],
            ist);
    }

    [Fact]
    public void Batterien_entsprechen_den_Vorgaben()
    {
        var ist = Regelleser.LadeEingebettet().Batterien
            .Select(b => (b.Id, b.Art, b.KapazitaetAh, Text(b.Quelle), b.Status));

        Assert.Equal(
            [
                ("lv-5", Batterieart.Niedervolt, 100, "PDF S. 2", RegelStatus.Bestaetigt),
                ("lv-16", Batterieart.Niedervolt, 314, "Datenblatt SE-F16", RegelStatus.Offen),
                ("hv-5", Batterieart.Hochvolt, 100, "PDF S. 2", RegelStatus.Bestaetigt),
            ],
            ist);
    }

    [Fact]
    public void Regeln_entsprechen_den_Vorgaben()
    {
        var ist = Regelleser.LadeEingebettet().Regeln
            .Select(r => $"{r.Id} | {Beschreibe(r.Wert)} | {r.Einheit} | {Text(r.Quelle)} | {r.Status}");

        Assert.Equal(
            [
                "sperre | aus |  | PDF S. 1 | Bestaetigt",
                "batterie.kapazitaet | NV: Module x Ah; HV: 100 | Ah | PDF S. 2 | Bestaetigt",
                "batterie.ladestrom | Tabelle | A | PDF S. 2, Antwort 4 | Bestaetigt",
                "batterie.entladestrom | wie batterie.ladestrom | A | PDF S. 2, Antwort 4 | Bestaetigt",
                "batterie.typ | Lithium |  | PDF S. 2 | Bestaetigt",
                "batterie.aktivieren | aus |  | PDF S. 2 | Bestaetigt",
                "netzladung.aktiv | ein |  | PDF S. 2 | Bestaetigt",
                "netzladung.strom.inbetriebnahme | NV: wie batterie.ladestrom; HV: 10 | A | PDF S. 2 | Bestaetigt",
                "netzladung.strom.betrieb | wie batterie.ladestrom | A | PDF S. 2 | Bestaetigt",
                "netzsignal | ein |  | Antwort 14 | Bestaetigt",
                "batterie.schwach | 10 | % | PDF S. 3 | Bestaetigt",
                "arbeitsmodus | Zero Export To CT |  | PDF S. 4 | Bestaetigt",
                "solarverkauf | ein |  | PDF S. 4 | Bestaetigt",
                "lastzuerst | ein |  | PDF S. 4 | Bestaetigt",
                "solar.max | Wp der Eckdaten | Wp | PDF S. 4 | Bestaetigt",
                "nutzungszeiten.aktiv | ein |  | PDF S. 5 | Bestaetigt",
                "nutzungszeiten.soc | 12 | % | PDF S. 5, Antwort 6 | Bestaetigt",
                "nutzungszeiten.netz | alle ein |  | PDF S. 5 | Bestaetigt",
                "wochentage | alle ein |  | PDF S. 5 | Bestaetigt",
                "netzcode | EN50549_1_Switzerland |  | PDF S. 6 | Bestaetigt",
                "netz.phase | 0/240/120 |  | PDF S. 6 | Bestaetigt",
                "netz.spannung | 230/400 | V | PDF S. 6 | Bestaetigt",
                "pf | 1.000 |  | PDF S. 6 | Bestaetigt",
                "qu.aktiv | ein |  | PDF S. 7 | Bestaetigt",
                "qu.q1 | cos phi | % | PDF S. 7 | Bestaetigt",
                "qu.q4 | cos phi | % | PDF S. 7, Minus bei 0.90 und 0.95 abgeleitet | Bestaetigt",
                "mikro-inverter | ein |  | PDF S. 8 | Bestaetigt",
                "signalinsel | ein |  | PDF S. 8 | Bestaetigt",
                "modbus.adresse | 01 |  | PDF S. 9 | Bestaetigt",
            ],
            ist);
    }

    [Fact]
    public void Stromtabelle_enthaelt_nur_bestaetigte_Zeilen()
    {
        var tabelle = Assert.IsType<Stromtabelle>(Regel("batterie.ladestrom").Wert);

        Assert.Equal(
            [
                ("lv-12", "lv-5", (int?)2, 100, "PDF S. 2", RegelStatus.Bestaetigt),
                ("lv-12", "lv-5", 4, 240, "Antwort 4", RegelStatus.Bestaetigt),
                ("hv-30", "hv-5", null, 37, "PDF S. 2", RegelStatus.Bestaetigt),
                ("hv-50", "hv-5", null, 50, "PDF S. 2", RegelStatus.Bestaetigt),
            ],
            tabelle.Eintraege.Select(e =>
                (e.ModellId, e.BatterieId, e.Module, e.Ampere, Text(e.Quelle), e.Status)));
    }

    [Theory]
    [InlineData("qu.q1", "0.90", "49", "PDF S. 7")]
    [InlineData("qu.q1", "0.92", "43.6", "PDF S. 7")]
    [InlineData("qu.q1", "0.95", "33", "PDF S. 7")]
    [InlineData("qu.q4", "0.90", "-49", "PDF S. 7, Minus abgeleitet")]
    [InlineData("qu.q4", "0.92", "-43.6", "PDF S. 7")]
    [InlineData("qu.q4", "0.95", "-33", "PDF S. 7, Minus abgeleitet")]
    public void CosPhi_Tabelle(string id, string cosPhi, string wert, string quelle)
    {
        var tabelle = Assert.IsType<CosPhiTabelle>(Regel(id).Wert);
        var gesucht = decimal.Parse(cosPhi, System.Globalization.CultureInfo.InvariantCulture);

        var eintrag = Assert.Single(tabelle.Eintraege, e => e.CosPhi == gesucht);

        Assert.Equal(3, tabelle.Eintraege.Count);
        Assert.Equal((wert, quelle, RegelStatus.Bestaetigt),
            (eintrag.Wert, Text(eintrag.Quelle), eintrag.Status));
    }

    [Fact]
    public void Gueltiges_Minimum_laedt()
    {
        Assert.Equal("9.9", Lade(Minimal()).Version);
    }

    [Fact]
    public void Regel_ohne_Quelle_wird_abgelehnt()
    {
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest").Remove("quelle"));
    }

    [Fact]
    public void Doppelte_Id_wird_abgelehnt()
    {
        Abgelehnt("fest", w => Verdopple(w, "regeln", "fest"));
    }

    [Fact]
    public void Unbekannter_Status_wird_abgelehnt()
    {
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["status"] = "vielleicht");
    }

    [Theory]
    [InlineData("dokument")]
    [InlineData("stelle")]
    public void Leere_Quelle_wird_abgelehnt(string feld)
    {
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["quelle"]![feld] = " ");
    }

    [Theory]
    [InlineData("modelle", "m-nv")]
    [InlineData("batterien", "b-nv")]
    public void Modell_und_Batterie_brauchen_Quelle_und_Status(string liste, string id)
    {
        Abgelehnt(id, w => Zeile(w, liste, id).Remove("quelle"));
        Abgelehnt(id, w => Zeile(w, liste, id).Remove("status"));
    }

    [Theory]
    [InlineData("modelle", "m-nv")]
    [InlineData("batterien", "b-nv")]
    public void Doppeltes_Modell_und_doppelte_Batterie_werden_abgelehnt(string liste, string id)
    {
        Abgelehnt(id, w => Verdopple(w, liste, id));
    }

    [Theory]
    [InlineData("quelle")]
    [InlineData("status")]
    public void Tabelleneintrag_braucht_Quelle_und_Status(string feld)
    {
        Abgelehnt("strom", w => Eintrag(w, "strom").Remove(feld));
        Abgelehnt("cos", w => Eintrag(w, "cos").Remove(feld));
    }

    [Fact]
    public void Unbekannte_Bedingung_wird_abgelehnt()
    {
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["nurBei"] = "vollmond");
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["nurEinrichtung"] = "ja");
    }

    [Fact]
    public void Unbekannte_Art_wird_abgelehnt()
    {
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["wert"]!["art"] = "formel");
    }

    [Fact]
    public void Verweis_auf_unbekannte_Regel_wird_abgelehnt()
    {
        Abgelehnt("verweis", w => Zeile(w, "regeln", "verweis")["wert"]!["regel"] = "gibtsnicht");
    }

    [Fact]
    public void Verweis_im_Kreis_wird_abgelehnt()
    {
        Abgelehnt("verweis", w => Zeile(w, "regeln", "verweis")["wert"]!["regel"] = "verweis");
    }

    [Theory]
    [InlineData("modell", "gibtsnicht")]
    [InlineData("batterie", "gibtsnicht")]
    [InlineData("batterie", "b-hv")]
    public void Falscher_Tabellenverweis_wird_abgelehnt(string feld, string wert)
    {
        Abgelehnt("strom", w => Eintrag(w, "strom")[feld] = wert);
    }

    [Fact]
    public void Strom_ueber_der_Geraetegrenze_wird_abgelehnt()
    {
        Abgelehnt("strom", w => Eintrag(w, "strom")["ampere"] = 241);
    }

    [Fact]
    public void Niedervolt_Eintrag_ohne_Modulzahl_wird_abgelehnt()
    {
        Abgelehnt("strom", w => Eintrag(w, "strom").Remove("module"));
    }

    [Fact]
    public void Hochvolt_Eintrag_mit_Modulzahl_wird_abgelehnt()
    {
        Abgelehnt("strom", w =>
        {
            var eintrag = Eintrag(w, "strom");
            eintrag["modell"] = "m-hv";
            eintrag["batterie"] = "b-hv";
        });
    }

    [Fact]
    public void Doppelter_Tabelleneintrag_wird_abgelehnt()
    {
        Abgelehnt("strom", w => VerdoppleEintrag(w, "strom"));
        Abgelehnt("cos", w => VerdoppleEintrag(w, "cos"));
    }

    [Theory]
    [InlineData("cosPhi", "0.91")]
    [InlineData("cosPhi", "0,92")]
    [InlineData("wert", "43,6")]
    public void Falscher_CosPhi_Eintrag_wird_abgelehnt(string feld, string wert)
    {
        Abgelehnt("cos", w => Eintrag(w, "cos")[feld] = wert);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Fehlende_Version_wird_abgelehnt(string? version)
    {
        Abgelehnt("version", w =>
        {
            w.Remove("version");
            if (version is not null)
            {
                w["version"] = version;
            }
        });
    }

    [Theory]
    [InlineData("modelle")]
    [InlineData("batterien")]
    [InlineData("regeln")]
    public void Fehlende_oder_leere_Liste_wird_abgelehnt(string liste)
    {
        Abgelehnt(liste, w => w.Remove(liste));
        Abgelehnt(liste, w => w[liste] = new JsonArray());
    }

    [Fact]
    public void Unbekannte_Eigenschaft_wird_abgelehnt()
    {
        Abgelehnt("regelwerk", w => w["extra"] = 1);
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["extra"] = 1);
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["quelle"]!["extra"] = 1);
        Abgelehnt("fest", w => Zeile(w, "regeln", "fest")["wert"]!["extra"] = 1);
        Abgelehnt("m-nv", w => Zeile(w, "modelle", "m-nv")["extra"] = 1);
        Abgelehnt("b-nv", w => Zeile(w, "batterien", "b-nv")["extra"] = 1);
        Abgelehnt("strom", w => Eintrag(w, "strom")["extra"] = 1);
    }

    [Fact]
    public void Doppelte_Eigenschaft_wird_abgelehnt()
    {
        var json = Minimal().ToJsonString()
            .Replace("\"text\":\"1\"", "\"text\":\"1\",\"text\":\"2\"");

        var fehler = Assert.Throws<RegelFehler>(() => Lade(json));

        Assert.Equal("fest", fehler.Id);
    }

    [Theory]
    [InlineData("modelle", "m-nv", "geraeteMaxA")]
    [InlineData("batterien", "b-nv", "kapazitaetAh")]
    public void Zahl_muss_positiv_und_ganz_sein(string liste, string id, string feld)
    {
        Abgelehnt(id, w => Zeile(w, liste, id)[feld] = 0);
        Abgelehnt(id, w => Zeile(w, liste, id)[feld] = "12");
        Abgelehnt(id, w => Zeile(w, liste, id)[feld] = 1.5);
    }

    [Fact]
    public void Leistung_ist_positiv_und_darf_Nachkommastellen_haben()
    {
        Abgelehnt("m-nv", w => Zeile(w, "modelle", "m-nv")["leistungKw"] = 0);
        Abgelehnt("m-nv", w => Zeile(w, "modelle", "m-nv")["leistungKw"] = -1.5);
        Abgelehnt("m-nv", w => Zeile(w, "modelle", "m-nv")["leistungKw"] = "12");

        var werk = Minimal();
        Zeile(werk, "modelle", "m-nv")["leistungKw"] = 29.9;
        Assert.Equal(29.9m, Lade(werk.ToJsonString()).Modelle.Single(m => m.Id == "m-nv").LeistungKw);
    }

    [Fact]
    public void Eintrag_ohne_Id_wird_mit_seiner_Stelle_gemeldet()
    {
        Abgelehnt("regeln[0]", w => Zeile(w, "regeln", "fest").Remove("id"));
    }

    [Fact]
    public void Kaputtes_Json_wird_abgelehnt()
    {
        var fehler = Assert.Throws<RegelFehler>(() => Lade("{"));

        Assert.Equal("regelwerk", fehler.Id);
    }

    // 0xC3 0x28 ist keine gültige UTF-8-Folge.
    [Theory]
    [InlineData("\"text\":\"1\"", "\"text\":\"#\"")]
    [InlineData("\"version\"", "\"#\":1,\"version\"")]
    public void Ungueltiges_Utf8_wird_abgelehnt(string alt, string neu)
    {
        var teile = Minimal().ToJsonString().Replace(alt, neu).Split('#');
        Assert.Equal(2, teile.Length);
        byte[] bytes = [.. Encoding.UTF8.GetBytes(teile[0]), 0xC3, 0x28,
            .. Encoding.UTF8.GetBytes(teile[1])];

        var fehler = Assert.Throws<RegelFehler>(() => Regelleser.Lade(new MemoryStream(bytes)));

        Assert.Equal("regelwerk", fehler.Id);
    }

    [Fact]
    public void Json_mit_Bytereihenfolgemarke_laedt()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Minimal().ToJsonString())];

        Assert.Equal("9.9", Regelleser.Lade(new MemoryStream(bytes)).Version);
    }

    private static Regel Regel(string id) =>
        Regelleser.LadeEingebettet().Regeln.Single(r => r.Id == id);

    private static string Text(Quelle quelle) => $"{quelle.Dokument} {quelle.Stelle}";

    private static string Beschreibe(Regelwert wert) => wert switch
    {
        Festwert f => f.Text,
        ModuleMalAh => "Module x Ah",
        Stromtabelle => "Tabelle",
        WieRegel w => $"wie {w.RegelId}",
        WpAusEckdaten => "Wp der Eckdaten",
        CosPhiTabelle => "cos phi",
        NachBatterieart n => $"NV: {Beschreibe(n.Niedervolt)}; HV: {Beschreibe(n.Hochvolt)}",
        _ => throw new InvalidOperationException(wert.GetType().Name),
    };

    private static Regelwerk Lade(string json)
    {
        using var strom = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return Regelleser.Lade(strom);
    }

    private static Regelwerk Lade(JsonObject werk) => Lade(werk.ToJsonString());

    private static void Abgelehnt(string id, Action<JsonObject> aenderung)
    {
        var werk = Minimal();
        aenderung(werk);

        var fehler = Assert.Throws<RegelFehler>(() => Lade(werk));

        Assert.Equal(id, fehler.Id);
        Assert.Contains(id, fehler.Message);
    }

    private static JsonObject Zeile(JsonObject werk, string liste, string id) =>
        werk[liste]!.AsArray().Select(z => z!.AsObject()).First(z => (string?)z["id"] == id);

    private static JsonObject Eintrag(JsonObject werk, string regel) =>
        Zeile(werk, "regeln", regel)["wert"]!["eintraege"]![0]!.AsObject();

    private static void Verdopple(JsonObject werk, string liste, string id) =>
        werk[liste]!.AsArray().Add(Zeile(werk, liste, id).DeepClone());

    private static void VerdoppleEintrag(JsonObject werk, string regel) =>
        Zeile(werk, "regeln", regel)["wert"]!["eintraege"]!.AsArray()
            .Add(Eintrag(werk, regel).DeepClone());

    // Erfundene Testdaten, keine echten Sollwerte.
    private static JsonObject Minimal() => JsonNode.Parse("""
        {
          "version": "9.9",
          "modelle": [
            { "id": "m-nv", "name": "Test NV", "leistungKw": 12, "art": "niedervolt", "geraeteMaxA": 240,
              "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt" },
            { "id": "m-hv", "name": "Test HV", "leistungKw": 30, "art": "hochvolt", "geraeteMaxA": 50,
              "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt" }
          ],
          "batterien": [
            { "id": "b-nv", "name": "Test NV", "art": "niedervolt", "kapazitaetAh": 100,
              "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt" },
            { "id": "b-hv", "name": "Test HV", "art": "hochvolt", "kapazitaetAh": 100,
              "quelle": { "dokument": "Test", "stelle": "1" }, "status": "offen" }
          ],
          "regeln": [
            { "id": "fest", "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt",
              "wert": { "art": "festwert", "text": "1" } },
            { "id": "verweis", "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt",
              "wert": { "art": "wie-regel", "regel": "fest" } },
            { "id": "strom", "einheit": "A", "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt",
              "wert": { "art": "stromtabelle", "eintraege": [
                { "modell": "m-nv", "batterie": "b-nv", "module": 2, "ampere": 1,
                  "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt" } ] } },
            { "id": "cos", "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt",
              "wert": { "art": "cosphi", "eintraege": [
                { "cosPhi": "0.92", "wert": "1.5",
                  "quelle": { "dokument": "Test", "stelle": "1" }, "status": "bestätigt" } ] } }
          ]
        }
        """)!.AsObject();
}
