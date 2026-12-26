using System.Globalization;
using Microsoft.Data.Sqlite;
using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class AnlagenSpeicherTests : IDisposable
{
    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly AnlagenSpeicher _speicher;

    public AnlagenSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _speicher = new AnlagenSpeicher(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private static Anlage Beispiel(string name = "Testanlage", decimal? cosPhi = 0.92m) => new(
        Guid.NewGuid(), name, "Musterdorf", Anlagenart.Bestand,
        new Eckdaten("modell-a", "batterie-b", 3, 12500, cosPhi, true, false),
        "Typ X", "SN-000", "1.2.3",
        new DateTimeOffset(2026, 3, 29, 2, 30, 15, TimeSpan.FromHours(2)).AddTicks(1234567));

    private Anlage Gespeichert(string name = "Testanlage")
    {
        var anlage = Beispiel(name);
        _speicher.Speichere(anlage);
        return anlage;
    }

    private static Istwert Ist(Guid id, string wert, string sollwert = "spannung") =>
        new(id, sollwert, wert, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)),
            Herkunft.Abgetippt);

    [Fact]
    public void Anlage_speichern_und_laden()
    {
        var mit = Beispiel("A mit");
        var ohne = Beispiel("B ohne", cosPhi: null) with
        {
            Art = Anlagenart.Neu,
            Eckdaten = new Eckdaten("m", "b", 0, 0, null, false, true),
        };
        _speicher.Speichere(mit);
        _speicher.Speichere(ohne);

        var geladen = _speicher.Alle();

        Assert.Equal([mit, ohne], geladen);
        Assert.Equal(mit.Geaendert.Offset, geladen[0].Geaendert.Offset);
        Assert.Equal(mit.Geaendert.Ticks, geladen[0].Geaendert.Ticks);
        Assert.Null(geladen[1].Eckdaten.CosPhi);
    }

    [Theory]
    [InlineData("de-CH")]
    [InlineData("de-DE")]
    public void Zahlen_und_Daten_sind_unabhaengig_von_der_Kultur(string kultur)
    {
        var vorher = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(kultur);
        try
        {
            var anlage = Beispiel(cosPhi: 0.920m);
            _speicher.Speichere(anlage);

            Assert.Equal("0.920", Testordner.Sql(_ordner.Datei(), "SELECT cos_phi FROM anlagen"));
            Assert.Equal("2026-03-29T02:30:15.1234567+02:00",
                Testordner.Sql(_ordner.Datei(), "SELECT geaendert FROM anlagen"));
            var geladen = Assert.Single(_speicher.Alle());
            Assert.Equal("0.920", geladen.Eckdaten.CosPhi!.Value.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            CultureInfo.CurrentCulture = vorher;
        }
    }

    [Fact]
    public void Umlaute_und_Anfuehrungszeichen_bleiben_erhalten()
    {
        var anlage = Beispiel("Zürcher Höfli «Süd» / O'Brien \"Test\"; DROP TABLE anlagen;--") with { Ort = "Wädenswil ☀" };
        _speicher.Speichere(anlage);

        Assert.Equal(anlage, Assert.Single(_speicher.Alle()));
    }

    [Fact]
    public void Erneutes_Speichern_aendert_die_Anlage_und_behaelt_alles_Zugehoerige()
    {
        var anlage = Gespeichert();
        _speicher.SetzeSchritt(anlage.Id, "batterie", Schrittstand.Erledigt);
        _speicher.SpeichereIstwert(Ist(anlage.Id, "43.6"));
        _speicher.SpeichereEntscheidung(new(anlage.Id, "spannung", Entscheid.Angenommen, ""));

        var geaendert = anlage with { Name = "Neuer Name" };
        _speicher.Speichere(geaendert);

        Assert.Equal(geaendert, Assert.Single(_speicher.Alle()));
        Assert.Single(_speicher.Schritte(anlage.Id));
        Assert.Single(_speicher.Istwerte(anlage.Id));
        Assert.Single(_speicher.Entscheidungen(anlage.Id));
    }

    [Fact]
    public void Letzter_Stand_gewinnt()
    {
        var anlage = Gespeichert();

        _speicher.SetzeSchritt(anlage.Id, "batterie", Schrittstand.Erledigt);
        _speicher.SetzeSchritt(anlage.Id, "batterie", Schrittstand.Spaeter);
        _speicher.SpeichereIstwert(Ist(anlage.Id, "1"));
        _speicher.SpeichereIstwert(Ist(anlage.Id, "2"));
        _speicher.SpeichereEntscheidung(new(anlage.Id, "spannung", Entscheid.Abgelehnt, "Grund"));
        _speicher.SpeichereEntscheidung(new(anlage.Id, "spannung", Entscheid.Offen, ""));

        Assert.Equal(Schrittstand.Spaeter, _speicher.Schritte(anlage.Id)["batterie"]);
        Assert.Equal(Ist(anlage.Id, "2"), Assert.Single(_speicher.Istwerte(anlage.Id)));
        Assert.Equal(new(anlage.Id, "spannung", Entscheid.Offen, ""),
            Assert.Single(_speicher.Entscheidungen(anlage.Id)));
    }

    [Fact]
    public void Unbekannte_Anlage_wird_abgewiesen()
    {
        var fremd = Guid.NewGuid();

        Action[] schreibversuche =
        [
            () => _speicher.SetzeSchritt(fremd, "batterie", Schrittstand.Erledigt),
            () => _speicher.SpeichereIstwert(Ist(fremd, "1")),
            () => _speicher.SpeichereEntscheidung(new(fremd, "x", Entscheid.Angenommen, "")),
        ];

        foreach (var versuch in schreibversuche)
        {
            var fehler = Assert.Throws<AnlageUnbekannt>(versuch);
            Assert.Contains("gibt es nicht", fehler.Message);
        }
        Assert.Empty(_speicher.Istwerte(fremd));
    }

    [Theory]
    [InlineData(Herkunft.Abgetippt)]
    [InlineData(Herkunft.Ausgelesen)]
    public void Herkunft_des_Istwerts_bleibt_erhalten(Herkunft herkunft)
    {
        var anlage = Gespeichert();
        var wert = Ist(anlage.Id, "43.6") with { Herkunft = herkunft };

        _speicher.SpeichereIstwert(Ist(anlage.Id, "1") with { Herkunft = Herkunft.Ausgelesen });
        _speicher.SpeichereIstwert(wert);

        Assert.Equal(wert, Assert.Single(_speicher.Istwerte(anlage.Id)));
        Assert.Equal(herkunft.ToString(), Testordner.Sql(_ordner.Datei(), "SELECT herkunft FROM istwerte"));
    }

    [Fact]
    public void Unbekannte_Herkunft_wird_nicht_gespeichert()
    {
        var anlage = Gespeichert();

        Assert.Throws<SqliteException>(() =>
            _speicher.SpeichereIstwert(Ist(anlage.Id, "1") with { Herkunft = (Herkunft)7 }));
        Assert.Empty(_speicher.Istwerte(anlage.Id));
    }

    [Fact]
    public void Fortschritt_ueberlebt_Neustart()
    {
        var anlage = Gespeichert();
        _speicher.SetzeSchritt(anlage.Id, "batterie", Schrittstand.Erledigt);

        var kopie = _ordner.Stromausfall(_ordner.Datei());

        using var neu = Datenbank.Oeffne(kopie);
        Assert.Equal(Schrittstand.Erledigt, new AnlagenSpeicher(neu).Schritte(anlage.Id)["batterie"]);
    }

    [Fact]
    public void Loeschen_entfernt_alles()
    {
        var weg = Gespeichert("weg");
        var bleibt = Gespeichert("bleibt");
        foreach (var id in new[] { weg.Id, bleibt.Id })
        {
            _speicher.SetzeSchritt(id, "batterie", Schrittstand.Erledigt);
            _speicher.SpeichereIstwert(Ist(id, "1"));
            _speicher.SpeichereEntscheidung(new(id, "spannung", Entscheid.Angenommen, ""));
        }

        _speicher.Loesche(weg.Id);

        Assert.Equal(bleibt, Assert.Single(_speicher.Alle()));
        Assert.Empty(_speicher.Schritte(weg.Id));
        Assert.Empty(_speicher.Istwerte(weg.Id));
        Assert.Empty(_speicher.Entscheidungen(weg.Id));
        Assert.Single(_speicher.Schritte(bleibt.Id));
        Assert.Single(_speicher.Istwerte(bleibt.Id));
        Assert.Single(_speicher.Entscheidungen(bleibt.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \t\n")]
    public void Ablehnung_braucht_Begruendung(string begruendung)
    {
        var anlage = Gespeichert();

        Assert.Throws<ArgumentException>(() =>
            _speicher.SpeichereEntscheidung(new(anlage.Id, "spannung", Entscheid.Abgelehnt, begruendung)));
        Assert.Empty(_speicher.Entscheidungen(anlage.Id));
    }

    [Fact]
    public void Bemerkung_ist_anfangs_leer_und_wird_gespeichert()
    {
        var anlage = Gespeichert();
        var andere = Gespeichert("andere");
        Assert.Equal("", _speicher.Bemerkung(anlage.Id));

        _speicher.SetzeBemerkung(anlage.Id, "erste");
        _speicher.SetzeBemerkung(anlage.Id, "Schlüssel beim Nachbarn\n«Zähler» links");

        Assert.Equal("Schlüssel beim Nachbarn\n«Zähler» links", _speicher.Bemerkung(anlage.Id));
        Assert.Equal("", _speicher.Bemerkung(andere.Id));
    }

    [Fact]
    public void Speichern_der_Anlage_behaelt_die_Bemerkung()
    {
        var anlage = Gespeichert();
        _speicher.SetzeBemerkung(anlage.Id, "bleibt");

        _speicher.Speichere(anlage with { Name = "Neuer Name" });

        Assert.Equal("bleibt", _speicher.Bemerkung(anlage.Id));
    }

    [Fact]
    public void Bemerkung_zu_unbekannter_Anlage_wird_abgewiesen()
    {
        var fremd = Guid.NewGuid();

        var fehler = Assert.Throws<AnlageUnbekannt>(() => _speicher.SetzeBemerkung(fremd, "x"));

        Assert.Contains("gibt es nicht", fehler.Message);
        Assert.Equal("", _speicher.Bemerkung(fremd));
    }

    private static Verbindungsdaten Zugang(Guid id) => new(id, "192.0.2.10", 4_100_000_001, 1,
        Verbindungsart.Solarman, "FW-Test 1.0", "modell-a");

    [Theory]
    [InlineData(Verbindungsart.Automatisch)]
    [InlineData(Verbindungsart.Solarman)]
    [InlineData(Verbindungsart.ModbusTcp)]
    public void Verbindung_speichern_und_laden(Verbindungsart art)
    {
        var anlage = Gespeichert();
        var andere = Gespeichert("andere");
        var daten = Zugang(anlage.Id) with { Verbindungsart = art };
        Assert.Null(_speicher.Verbindung(anlage.Id));

        _speicher.SpeichereVerbindung(daten);

        Assert.Equal(daten, _speicher.Verbindung(anlage.Id));
        Assert.Null(_speicher.Verbindung(andere.Id));
    }

    [Fact]
    public void Verbindung_ersetzen_auch_durch_lauter_leere_Werte()
    {
        var anlage = Gespeichert();
        var leer = new Verbindungsdaten(anlage.Id, null, null, null, null, null, null);
        _speicher.SpeichereVerbindung(leer);
        Assert.Equal(leer, _speicher.Verbindung(anlage.Id));

        _speicher.SpeichereVerbindung(Zugang(anlage.Id));
        Assert.Equal(Zugang(anlage.Id), _speicher.Verbindung(anlage.Id));

        _speicher.SpeichereVerbindung(leer);
        Assert.Equal(leer, _speicher.Verbindung(anlage.Id));
        Assert.Equal(1L, Testordner.Sql(_ordner.Datei(), "SELECT count(*) FROM verbindungen"));
    }

    [Fact]
    public void Speichern_der_Anlage_behaelt_die_Verbindung()
    {
        var anlage = Gespeichert();
        _speicher.SpeichereVerbindung(Zugang(anlage.Id));

        _speicher.Speichere(anlage with { Name = "Neuer Name" });

        Assert.Equal(Zugang(anlage.Id), _speicher.Verbindung(anlage.Id));
    }

    [Fact]
    public void Loeschen_der_Anlage_entfernt_ihre_Verbindung()
    {
        var weg = Gespeichert("weg");
        var bleibt = Gespeichert("bleibt");
        _speicher.SpeichereVerbindung(Zugang(weg.Id));
        _speicher.SpeichereVerbindung(Zugang(bleibt.Id));

        _speicher.Loesche(weg.Id);

        Assert.Null(_speicher.Verbindung(weg.Id));
        Assert.Equal(Zugang(bleibt.Id), _speicher.Verbindung(bleibt.Id));
        Assert.Equal(1L, Testordner.Sql(_ordner.Datei(), "SELECT count(*) FROM verbindungen"));
    }

    [Fact]
    public void Verbindung_zu_unbekannter_Anlage_wird_abgewiesen()
    {
        var fremd = Guid.NewGuid();

        var fehler = Assert.Throws<AnlageUnbekannt>(() => _speicher.SpeichereVerbindung(Zugang(fremd)));

        Assert.Contains("gibt es nicht", fehler.Message);
        Assert.Null(_speicher.Verbindung(fremd));
    }

    [Fact]
    public void Batterietyp_wird_gespeichert_und_ist_sonst_leer()
    {
        var anlage = Gespeichert();
        Assert.Equal("", Assert.Single(_speicher.Alle()).Batterietyp);

        var mitTyp = anlage with { Batterietyp = "Mustertyp «16» kWh" };
        _speicher.Speichere(mitTyp);

        Assert.Equal(mitTyp, Assert.Single(_speicher.Alle()));
    }

    [Fact]
    public void Schritt_bestaetigen_speichert_alles_zusammen()
    {
        var anlage = Gespeichert();
        _speicher.SpeichereIstwert(Ist(anlage.Id, "alt"));
        Istwert[] werte = [Ist(anlage.Id, "43.6"), Ist(anlage.Id, "100", "strom")];
        Entscheidung[] entscheide =
        [
            new(anlage.Id, "spannung", Entscheid.Angenommen, ""), new(anlage.Id, "strom", Entscheid.Abgelehnt, "Grund"),
        ];

        _speicher.BestaetigeSchritt(anlage.Id, "batterie", werte, entscheide);
        _speicher.BestaetigeSchritt(anlage.Id, "netz", [], []);

        Assert.Equal(werte, _speicher.Istwerte(anlage.Id));
        Assert.Equal(entscheide, _speicher.Entscheidungen(anlage.Id));
        Assert.Equal(2, _speicher.Schritte(anlage.Id).Count(s => s.Value == Schrittstand.Erledigt));
    }

    [Theory]
    [InlineData("Ablehnung ohne Begründung")]
    [InlineData("Istwert einer anderen Anlage")]
    [InlineData("Entscheidung einer anderen Anlage")]
    [InlineData("Datenbank lehnt den letzten Wert ab")]
    public void Gescheiterte_Bestaetigung_hinterlaesst_nichts(string fall)
    {
        var anlage = Gespeichert();
        var andere = Gespeichert("andere");
        _speicher.SpeichereIstwert(Ist(anlage.Id, "alt"));
        _speicher.SetzeSchritt(anlage.Id, "batterie", Schrittstand.Spaeter);
        List<Istwert> werte = [Ist(anlage.Id, "neu"), Ist(anlage.Id, "neu", "strom")];
        List<Entscheidung> entscheide = [new(anlage.Id, "spannung", Entscheid.Angenommen, "")];
        switch (fall)
        {
            case "Ablehnung ohne Begründung":
                entscheide.Add(new(anlage.Id, "strom", Entscheid.Abgelehnt, " "));
                break;
            case "Istwert einer anderen Anlage":
                werte.Add(Ist(andere.Id, "neu"));
                break;
            case "Entscheidung einer anderen Anlage":
                entscheide.Add(new(andere.Id, "strom", Entscheid.Angenommen, ""));
                break;
            default:
                werte.Add(Ist(anlage.Id, "neu", "x") with { Herkunft = (Herkunft)7 });
                break;
        }

        void Versuch() => _speicher.BestaetigeSchritt(anlage.Id, "batterie", werte, entscheide);
        if (fall.StartsWith("Datenbank", StringComparison.Ordinal))
            Assert.Throws<SqliteException>(Versuch);
        else
            Assert.Throws<ArgumentException>(Versuch);

        Assert.Equal(Ist(anlage.Id, "alt"), Assert.Single(_speicher.Istwerte(anlage.Id)));
        Assert.Empty(_speicher.Entscheidungen(anlage.Id));
        Assert.Empty(_speicher.Istwerte(andere.Id));
        Assert.Empty(_speicher.Entscheidungen(andere.Id));
        Assert.Equal(Schrittstand.Spaeter, _speicher.Schritte(anlage.Id)["batterie"]);
    }

    [Fact]
    public void Bestaetigung_zu_unbekannter_Anlage_wird_abgewiesen() =>
        Assert.Throws<AnlageUnbekannt>(() => _speicher.BestaetigeSchritt(Guid.NewGuid(), "batterie", [], []));

    [Fact]
    public void Einstellungen_speichern_und_lesen()
    {
        var einstellungen = new Einstellungen(_db);
        Assert.Null(einstellungen.Lies("zielordner"));

        einstellungen.Setze("zielordner", "C:\\Sicherung \"alt\"");
        einstellungen.Setze("zielordner", "D:\\Sicherung für Büro");

        Assert.Equal("D:\\Sicherung für Büro", einstellungen.Lies("zielordner"));
    }

    [Fact]
    public void Istwert_loeschen_trifft_nur_diesen()
    {
        var anlage = Gespeichert();
        var andere = Gespeichert("Andere");
        _speicher.SpeichereIstwert(Ist(anlage.Id, "1"));
        _speicher.SpeichereIstwert(Ist(anlage.Id, "2", "strom"));
        _speicher.SpeichereIstwert(Ist(andere.Id, "3"));

        _speicher.LoescheIstwert(anlage.Id, "spannung");
        _speicher.LoescheIstwert(anlage.Id, "spannung");

        Assert.Equal("strom", Assert.Single(_speicher.Istwerte(anlage.Id)).SollwertId);
        Assert.Equal("3", Assert.Single(_speicher.Istwerte(andere.Id)).Wert);
    }
}
