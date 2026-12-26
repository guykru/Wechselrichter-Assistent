using WrAssistent.DeyeLesen;

namespace WrAssistent.DeyeSchreiben.Tests;

public class SchreibplanTests
{
    private static readonly string[] Stroeme = ["batterie.ladestrom", "batterie.entladestrom", "netzladung.strom.betrieb"];

    private static Schreibposten Posten(string id, string wert, Dictionary<ushort, ushort>? register = null,
        Anlagenbezug? anlage = null, Schreibplan? plan = null, string? modellVonHand = null) =>
        Assert.Single((plan ?? Fall.Plan()).Erstelle(Fall.Auslesung(register ?? Fall.Geraet(), modellVonHand),
            anlage ?? Fall.Anlage, [Fall.Ziel(id, wert)]));

    [Theory]
    [InlineData("batterie.kapazitaet", "300", 102, 400, 300)]
    [InlineData("batterie.schwach", "9", 117, 10, 9)]
    [InlineData("batterie.ladestrom", "150", 108, 200, 150)]
    [InlineData("batterie.entladestrom", "150", 109, 210, 150)]
    [InlineData("netzladung.strom.betrieb", "150", 128, 190, 150)]
    [InlineData("netzladung.aktiv", "aus", 130, 1, 0)]
    [InlineData("solarverkauf", "aus", 145, 1, 0)]
    [InlineData("solar.max", "8700", 340, 14500, 8700)]
    public void Schreibbar(string id, string wert, int start, int vorher, int nachher)
    {
        var posten = Posten(id, wert);

        Assert.Equal((Postenstand.Schreibbar, ""), (posten.Stand, posten.Grund));
        Assert.Equal(start, posten.Start);
        Assert.Equal([(ushort)vorher], posten.Vorher);
        Assert.Equal([(ushort)nachher], posten.Nachher);
    }

    // Bit 1 «Generator» und Bit 5 «Sell» gehören nicht uns.
    [Fact]
    public void Fremde_Bits_bleiben()
    {
        var netz = Posten("nutzungszeiten.netz", "alle ein",
            Fall.Geraet((172, 32), (173, 34), (174, 0), (175, 1), (176, 2), (177, 3)));
        Assert.Equal([33, 35, 1, 1, 3, 3], netz.Nachher);

        var tage = Posten("wochentage", "alle ein", Fall.Geraet((146, 0x0103)));
        Assert.Equal([0x01FF], tage.Nachher);
    }

    // Zwei Werte in einem Register, wie es bei Hochvolt vorkommt.
    [Fact]
    public void Unerwartetes_oberes_Byte()
    {
        var posten = Posten("nutzungszeiten.soc", "12", Fall.Geraet((166, 12820)));
        Assert.Equal(Postenstand.Gesperrt, posten.Stand);
    }

    // Was die App nicht deuten kann, überschreibt sie nicht. Zurück käme sonst auch nur etwas Unverstandenes.
    [Theory]
    [InlineData("netzladung.aktiv", "ein", 130, 258)]
    [InlineData("netzladung.aktiv", "ein", 130, 2)]
    [InlineData("solarverkauf", "ein", 145, 256)]
    [InlineData("batterie.schwach", "9", 117, 5130)]
    [InlineData("nutzungszeiten.soc", "12", 168, 101)]
    [InlineData("solar.max", "14500", 340, 65000)]
    [InlineData("batterie.kapazitaet", "400", 102, 40000)]
    [InlineData("batterie.ladestrom", "150", 108, 281)]
    public void Unverstaendlicher_Inhalt_wird_nicht_ueberschrieben(string id, string wert, int register, int roh)
    {
        var posten = Posten(id, wert, Fall.Geraet((register, roh)));

        Assert.Equal(Postenstand.Gesperrt, posten.Stand);
        Assert.Contains("nicht deuten", posten.Grund);
    }

    [Fact]
    public void Rueckweg_nimmt_nichts_Unverstaendliches() => Assert.Equal(Postenstand.Gesperrt, Fall.Plan().Rueckweg(
        Fall.Auslesung(Fall.Geraet()), Fall.Anlage, "nutzungszeiten.soc", [12, 12, 200, 12, 12, 12]).Stand);

    [Fact]
    public void Nur_volle_Werte_werden_geschrieben()
    {
        Assert.Equal(Postenstand.Gesperrt, Posten("wochentage", "nicht alle ein", Fall.Geraet((146, 0))).Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("wochentage", "3", Fall.Geraet((146, 0))).Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.schwach", "9.5").Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.schwach", "").Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("netzladung.aktiv", "1").Stand);
    }

    [Theory]
    [InlineData("netzcode")]
    [InlineData("signalinsel")]
    [InlineData("modbus.adresse")]
    [InlineData("lastzuerst")]
    [InlineData("arbeitsmodus")]
    [InlineData("gibt.es.nicht")]
    public void Nicht_in_der_Karte(string id)
    {
        var posten = Posten(id, "1");
        Assert.Equal(Postenstand.Gesperrt, posten.Stand);
        Assert.Empty(posten.Nachher);
    }

    [Fact]
    public void Gesperrt_wegen_Geraet()
    {
        Assert.Contains("nicht unterstützt", Grund(Fall.Geraet((20, 100000 & 0xFFFF), (21, 100000 >> 16)))); // 10 kW
        Assert.Contains("von Hand", Grund(Fall.Geraet((20, 0), (21, 0)), vonHand: "lv-15"));
        Assert.Contains("nicht freigegeben", Grund(Fall.Geraet((20, 120000 & 0xFFFF), (21, 120000 >> 16)),
            Fall.Anlage with { ModellId = "lv-12" }));
        Assert.Contains("anderes Modell", Grund(anlage: Fall.Anlage with { ModellId = "lv-12" }));
        Assert.Contains("Seriennummer", Grund(anlage: Fall.Anlage with { Seriennummer = "TEST000002" }));
        Assert.Contains("Seriennummer", Grund(anlage: Fall.Anlage with { Seriennummer = " " }));
        Assert.Contains("Seriennummer", Grund(Fall.Geraet((3, 0), (4, 0), (5, 0), (6, 0), (7, 0)),
            Fall.Anlage with { Seriennummer = "" }));

        static string Grund(Dictionary<ushort, ushort>? register = null, Anlagenbezug? anlage = null, string? vonHand = null)
        {
            var posten = Posten("batterie.schwach", "9", register, anlage, modellVonHand: vonHand);
            Assert.Equal(Postenstand.Gesperrt, posten.Stand);
            return posten.Grund;
        }
    }

    [Fact]
    public void Freigabe_gilt_fuer_Stand_und_Protokollversion()
    {
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.schwach", "9", plan: Fall.Plan(testversion: false)).Stand);

        Assert.Equal(Postenstand.Schreibbar, Stand("1.5"));
        Assert.Equal(Postenstand.Gesperrt, Stand("1.4"));
        Assert.Equal(Postenstand.Gesperrt, Posten("solar.max", "8700", plan: Frei("1.5")).Stand); // nicht in der Freigabe

        static Schreibplan Frei(string protokoll) => Fall.Plan(Schreibkarte.Eingebettet with
        {
            Freigaben = [new("lv-15", protokoll, Freigabestand.Frei, ["batterie.schwach"], "Test")],
        }, testversion: false);

        static Postenstand Stand(string protokoll) => Posten("batterie.schwach", "9", plan: Frei(protokoll)).Stand;
    }

    [Fact]
    public void Register_nicht_gelesen()
    {
        var register = Fall.Geraet();
        register.Remove(168);
        Assert.Equal(Postenstand.Gesperrt, Posten("nutzungszeiten.soc", "13", register).Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.kapazitaet", "300", Fall.Geraet((102, 0xFFFF))).Stand);
    }

    [Theory]
    [InlineData(2, 200, 100, 100)]
    [InlineData(4, 400, 200, 200)]
    [InlineData(6, 600, 280, 280)] // 300 A der Batterie, 280 A des Wechselrichters
    [InlineData(8, 800, 280, 280)]
    public void Stromgrenze(int module, int ah, int laden, int entladen)
    {
        var anlage = Fall.Anlage with { Module = module };
        var geraet = Fall.Geraet((102, ah), (108, 1), (109, 1), (128, 1));

        Pruefe("batterie.ladestrom", laden);
        Pruefe("netzladung.strom.betrieb", laden);
        Pruefe("batterie.entladestrom", entladen);

        void Pruefe(string id, int grenze)
        {
            var erlaubt = Posten(id, $"{grenze}", geraet, anlage);
            Assert.Equal((Postenstand.Schreibbar, ""), (erlaubt.Stand, erlaubt.Grund));
            Assert.Contains($"höchstens {grenze} A", erlaubt.Grenze);
            var zuViel = Posten(id, $"{grenze + 1}", geraet, anlage);
            Assert.Equal(Postenstand.Gesperrt, zuViel.Stand);
            Assert.Contains(module < 6 ? $"{module} × 50 A" : "Wechselrichter", zuViel.Grund);
            Assert.Equal(Postenstand.Gesperrt, Posten(id, "-1", geraet, anlage).Stand);
        }
    }

    [Fact]
    public void Stromgrenze_laden_und_entladen_verschieden()
    {
        var anlage = Fall.Anlage with { BatterieId = "lv-16", Batterietyp = " se-f16-a ", Module = 1 };
        var geraet = Fall.Geraet((102, 314));

        Assert.Equal(Postenstand.Schreibbar, Posten("batterie.ladestrom", "95", geraet, anlage).Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.ladestrom", "96", geraet, anlage).Stand);
        Assert.Equal(Postenstand.Schreibbar, Posten("batterie.entladestrom", "157", geraet, anlage).Stand);
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.entladestrom", "158", geraet, anlage).Stand);
    }

    [Theory]
    [InlineData("", "lv-5", 4)]
    [InlineData("SE-G5.1 Pro", "lv-5", 4)]
    [InlineData("SE-F16-A", "lv-5", 4)]
    [InlineData("SE-G5.1 Pro-B", "lv-5", 0)]
    [InlineData("SE-G5.1 Pro-B", "lv-5", 3)] // im Gerät stehen 400 Ah
    public void Ohne_Batteriegrenze_kein_Strom(string typ, string batterie, int module)
    {
        var anlage = Fall.Anlage with { Batterietyp = typ, BatterieId = batterie, Module = module };

        Assert.All(Stroeme, id => Assert.Equal(Postenstand.Gesperrt, Posten(id, "10", anlage: anlage).Stand));
        Assert.Equal(Postenstand.Schreibbar, Posten("batterie.schwach", "9", anlage: anlage).Stand);
    }

    [Fact]
    public void Abstand_stimmt_auch_dazwischen()
    {
        var hoch = Beide(20, 30, "10", "12");
        Assert.Equal(Postenstand.Schreibbar, hoch["batterie.schwach"].Stand);
        Assert.Equal(Postenstand.Gesperrt, hoch["nutzungszeiten.soc"].Stand);
        Assert.Contains("Zuerst «Batterie schwach»", hoch["nutzungszeiten.soc"].Grund);

        var tief = Beide(5, 8, "10", "12");
        Assert.Equal(Postenstand.Gesperrt, tief["batterie.schwach"].Stand);
        Assert.Contains("Zuerst die Nutzungszeiten", tief["batterie.schwach"].Grund);
        Assert.Equal(Postenstand.Schreibbar, tief["nutzungszeiten.soc"].Stand);

        // Eine einzige tiefe Nutzungszeit genügt.
        var register = Fall.Geraet((117, 5), (170, 11));
        Assert.Equal(Postenstand.Gesperrt, Posten("batterie.schwach", "10", register).Stand);

        static Dictionary<string, Schreibposten> Beide(int schwach, int soc, string neuSchwach, string neuSoc)
        {
            var register = Fall.Geraet([(117, schwach), .. Enumerable.Range(166, 6).Select(r => (r, soc))]);
            return Fall.Plan().Erstelle(Fall.Auslesung(register), Fall.Anlage,
                [Fall.Ziel("batterie.schwach", neuSchwach), Fall.Ziel("nutzungszeiten.soc", neuSoc)])
                .ToDictionary(p => p.Ziel.SollwertId);
        }
    }

    [Fact]
    public void Gleicher_Wert()
    {
        Assert.Equal(Postenstand.SchonRichtig, Posten("batterie.schwach", "10").Stand);
        Assert.Equal(Postenstand.SchonRichtig, Posten("nutzungszeiten.netz", "alle ein", Fall.Geraet((172, 33))).Stand);
    }

    [Fact]
    public void Rueckweg()
    {
        var plan = Fall.Plan();

        // Neu geschrieben wird nur 255, zurück geht aber jeder frühere Stand.
        var tage = plan.Rueckweg(Fall.Auslesung(Fall.Geraet()), Fall.Anlage, "wochentage", [62]);
        Assert.Equal((Postenstand.Schreibbar, 62), (tage.Stand, tage.Nachher[0]));

        // «Sell» wurde inzwischen am Display gesetzt und bleibt.
        var netz = plan.Rueckweg(Fall.Auslesung(Fall.Geraet((172, 33))), Fall.Anlage, "nutzungszeiten.netz", [0, 1, 1, 1, 1, 1]);
        Assert.Equal([32, 1, 1, 1, 1, 1], netz.Nachher);

        Assert.Equal(Postenstand.Gesperrt, Fall.Plan(testversion: false)
            .Rueckweg(Fall.Auslesung(Fall.Geraet()), Fall.Anlage, "wochentage", [62]).Stand);
        Assert.Equal(Postenstand.Gesperrt, plan
            .Rueckweg(Fall.Auslesung(Fall.Geraet()), Fall.Anlage, "batterie.schwach", [11]).Stand); // 12 − 11 < 2
        Assert.Equal(Postenstand.Gesperrt, plan
            .Rueckweg(Fall.Auslesung(Fall.Geraet()), Fall.Anlage, "nutzungszeiten.soc", [12, 12]).Stand);
    }

    [Fact]
    public void Rueckweg_ueber_Stromgrenze()
    {
        var posten = Fall.Plan().Rueckweg(Fall.Auslesung(Fall.Geraet((102, 200), (108, 100))),
            Fall.Anlage with { Module = 2 }, "batterie.ladestrom", [280]);

        Assert.Equal(Postenstand.Gesperrt, posten.Stand);
        Assert.Contains("höchstens 100 A", posten.Grund);
    }
}
