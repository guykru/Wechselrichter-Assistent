using System.Text;
using System.Text.RegularExpressions;
using WrAssistent.Kern;

namespace WrAssistent.Deye.Tests;

public class SchritteTests
{
    private static readonly DeyeModul Modul = new();

    private static readonly string[] ElfSchritte =
    [
        "sperre", "batterie", "netzladung", "batterie-schwach", "arbeitsmodus", "nutzungszeiten",
        "wochentage", "netzcode", "cosphi", "signalinsel", "modbus",
    ];

    public static TheoryData<string, string> Anlagen => new()
    {
        { "lv-12", "lv-5" },
        { "hv-30", "hv-5" },
    };

    [Fact]
    public void Reihenfolge()
    {
        var schritte = Modul.Schritte(Niedervolt);

        Assert.Equal(ElfSchritte, schritte.Select(s => s.Id));
        Assert.Equal(Enumerable.Range(1, 11), schritte.Select(s => s.Nr));
    }

    [Fact]
    public void Weiterer_Wechselrichter()
    {
        var schritte = Modul.Schritte(Niedervolt with { WeitererWechselrichter = true });

        Assert.Equal(12, schritte.Count);
        var ids = schritte.Select(s => s.Id).ToList();
        Assert.Equal(ids.IndexOf("signalinsel") - 1, ids.IndexOf("mikro-inverter"));
        Assert.Equal(Enumerable.Range(1, 12), schritte.Select(s => s.Nr));
    }

    [Fact]
    public void Hochvolt_erinnert_an_Netzladung()
    {
        foreach (var weiterer in new[] { false, true })
        {
            var letzter = Modul.Schritte(Hochvolt with { WeitererWechselrichter = weiterer })[^1];

            Assert.Equal("netzladung-erhoehen", letzter.Id);
            Assert.Equal("netzladung.strom.betrieb", Assert.Single(letzter.Felder).SollwertId);
            Assert.DoesNotContain(
                Modul.Schritte(Niedervolt with { WeitererWechselrichter = weiterer }),
                s => s.Id == "netzladung-erhoehen");
        }
    }

    [Theory]
    [MemberData(nameof(Anlagen))]
    public void Signalinsel_zeigt_beide_Namen(string modell, string batterie)
    {
        var schritt = Schritt(Anlage(modell, batterie), "signalinsel");

        Assert.Contains(schritt.Felder,
            f => f.Name.Contains("Neutral to earth bonding", StringComparison.Ordinal));
        Assert.Contains(schritt.Felder,
            f => f.Name.Contains("Signal island mode", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Anlagen))]
    public void Sicherheitsrelevant(string modell, string batterie)
    {
        var heikel = Modul.Schritte(Anlage(modell, batterie)).Where(s => s.Sicherheitsrelevant);

        Assert.Equal(["netzcode", "signalinsel"], heikel.Select(s => s.Id));
        Assert.All(heikel, s => Assert.Contains("am Gerät", s.Titel));
    }

    [Theory]
    [MemberData(nameof(Anlagen))]
    public void Kein_Passwort(string modell, string batterie)
    {
        var sperre = Schritt(Anlage(modell, batterie), "sperre");
        var texte = sperre.Felder.Select(f => f.Name).Append(sperre.Titel).Append(sperre.Grund);

        Assert.Contains("laut Anleitung", sperre.Grund);
        Assert.All(texte, t => Assert.DoesNotMatch(new Regex(@"\d{4}"), t));
    }

    [Theory]
    [MemberData(nameof(Anlagen))]
    public void Jedes_Feld_hat_einen_Sollwert(string modell, string batterie)
    {
        var e = Anlage(modell, batterie) with { WeitererWechselrichter = true };
        var ids = Modul.Berechne(e).Werte.Select(w => w.Id).ToHashSet();

        Assert.All(Modul.Schritte(e), s => Assert.NotEmpty(s.Felder));
        Assert.All(
            Modul.Schritte(e).Where(s => s.Id is not ("sperre" or "mikro-inverter"))
                .SelectMany(s => s.Felder),
            f => Assert.Contains(f.SollwertId, ids));
    }

    [Theory]
    [MemberData(nameof(Anlagen))]
    public void Keine_Regel_vergessen(string modell, string batterie)
    {
        var e = Anlage(modell, batterie) with { WeitererWechselrichter = true };
        var regeln = Regelleser.LadeEingebettet().Regeln.Select(r => r.Id);
        // Bei Niedervolt gleicht der Betriebswert dem Wert bei der Inbetriebnahme.
        if (batterie == "lv-5")
        {
            regeln = regeln.Where(id => id != "netzladung.strom.betrieb");
        }

        var felder = Modul.Schritte(e).Where(s => s.Id is not ("sperre" or "mikro-inverter"))
            .SelectMany(s => s.Felder).Select(f => f.SollwertId);

        Assert.Equal(regeln.Order(StringComparer.Ordinal), felder.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("lv-12", 2)]
    [InlineData("lv-12", 4)]
    [InlineData("lv-12", 3)]
    [InlineData("lv-15", 4)]
    public void Niedervolt_braucht_keinen_eigenen_Betriebswert(string modell, int module)
    {
        var werte = Modul.Berechne(Niedervolt with { ModellId = modell, Module = module }).Werte;
        var anfang = werte.Single(w => w.Id == "netzladung.strom.inbetriebnahme");
        var betrieb = werte.Single(w => w.Id == "netzladung.strom.betrieb");

        Assert.Equal((anfang.Wert, anfang.Status), (betrieb.Wert, betrieb.Status));
    }

    [Theory]
    [InlineData("gibtsnicht", "lv-5")]
    [InlineData("lv-12", "gibtsnicht")]
    [InlineData("lv-12", "hv-5")]
    [InlineData("hv-30", "lv-5")]
    public void Ohne_passende_Anlage_keine_Schritte(string modell, string batterie)
    {
        Assert.Empty(Modul.Schritte(Anlage(modell, batterie)));
    }

    [Fact]
    public void Feldnamen_je_Batterieart()
    {
        var niedervolt = Schritt(Niedervolt, "batterie").Felder
            .Single(f => f.SollwertId == "batterie.aktivieren");
        var hochvolt = Schritt(Hochvolt, "batterie").Felder
            .Single(f => f.SollwertId == "batterie.aktivieren");

        Assert.Equal("Activate Battery", niedervolt.Name);
        Assert.Equal("Activate Battery (falls vorhanden)", hochvolt.Name);
    }

    [Fact]
    public void Nutzungszeiten_mit_Time_Of_Use()
    {
        var schritt = Schritt(Niedervolt, "nutzungszeiten");

        Assert.Equal("Time Of Use",
            schritt.Felder.Single(f => f.SollwertId == "nutzungszeiten.aktiv").Name);
        Assert.Contains("Gen", schritt.Grund);
    }

    [Fact]
    public void Menuenamen_sind_offen()
    {
        Assert.All(Modul.Schritte(Hochvolt with { WeitererWechselrichter = true }),
            s => Assert.Equal(RegelStatus.Offen, s.MenueStatus));
    }

    [Theory]
    [InlineData("\"titel\": \"T\",", "", "eins", "titel")]
    [InlineData("\"grund\": \"G\",", "", "eins", "grund")]
    [InlineData("\"titel\": \"T\"", "\"titel\": \" \"", "eins", "titel")]
    [InlineData("\"sollwert\": \"wochentage\"", "\"sollwert\": \"gibtsnicht\"", "eins", "gibtsnicht")]
    [InlineData("\"sollwert\": \"wochentage\"", "\"sollwert\": \"sperre\"", "eins", "sperre")]
    [InlineData("\"menueStatus\": \"offen\"", "\"menueStatus\": \"vielleicht\"", "eins", "vielleicht")]
    [InlineData("\"sicherheitsrelevant\": false", "\"sicherheitsrelevant\": \"nein\"", "eins", "sicherheitsrelevant")]
    [InlineData("\"name\": \"N\"", "\"name\": { \"niedervolt\": \"N\" }", "eins", "hochvolt")]
    [InlineData("\"grund\": \"G\",", "\"grund\": \"G\", \"tippfehler\": 1,", "eins", "tippfehler")]
    [InlineData("\"grund\": \"G\",", "\"grund\": \"G\", \"nurArt\": \"mittelvolt\",", "eins", "mittelvolt")]
    [InlineData("\"grund\": \"G\",", "\"grund\": \"G\", \"nurBei\": \"sonstwas\",", "eins", "sonstwas")]
    public void Fehlerhafte_Schritte_werden_abgelehnt(string alt, string neu, string schritt,
        string meldung)
    {
        Assert.Contains(alt, Muster);

        var fehler = Assert.Throws<RegelFehler>(() => Lade(Muster.Replace(alt, neu)));

        Assert.Equal(schritt, fehler.Id);
        Assert.Contains(meldung, fehler.Message);
    }

    [Fact]
    public void Doppelter_Schritt_wird_abgelehnt()
    {
        var einer = Muster[(Muster.IndexOf('[') + 1)..Muster.LastIndexOf(']')];

        var fehler = Assert.Throws<RegelFehler>(
            () => Lade($$"""{ "schritte": [ {{einer}}, {{einer}} ] }"""));

        Assert.Equal("eins", fehler.Id);
    }

    private const string Muster = """
        { "schritte": [ { "id": "eins", "titel": "T", "menue": "M", "seite": "S",
          "menueStatus": "offen", "grund": "G", "sicherheitsrelevant": false,
          "felder": [ { "name": "N", "sollwert": "wochentage" } ] } ] }
        """;

    private static void Lade(string json)
    {
        using var strom = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Schrittleser.Lade(strom, Regelleser.LadeEingebettet());
    }

    private static Eckdaten Niedervolt => Anlage("lv-12", "lv-5");

    private static Eckdaten Hochvolt => Anlage("hv-30", "hv-5");

    private static Eckdaten Anlage(string modell, string batterie) =>
        new(modell, batterie, Module: 2, Wp: 9800, CosPhi: 0.92m,
            WeitererWechselrichter: false, Generator: false);

    private static Schritt Schritt(Eckdaten e, string id) =>
        Modul.Schritte(e).Single(s => s.Id == id);
}
