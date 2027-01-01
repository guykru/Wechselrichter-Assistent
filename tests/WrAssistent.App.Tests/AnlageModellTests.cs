using System.Globalization;
using Microsoft.Data.Sqlite;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

// Ohne Fenster: Rechnen, Speichern, Warnen.
public sealed class AnlageModellTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    [Fact]
    public void Neue_Anlage_ist_sofort_gespeichert()
    {
        _t.LegeNeue();

        var anlage = Assert.Single(_t.Speicher.Alle());
        Assert.Equal((Anlagenart.Neu, 0, null), (anlage.Art, anlage.Eckdaten.Wp, anlage.Eckdaten.CosPhi));
        Assert.Equal(anlage.Id, _t.Haupt.Gewaehlt!.Id);
    }

    // Eine Vorauswahl, die niemand bemerkt, ergäbe falsche Sollwerte.
    [Theory]
    [InlineData(Anlagenart.Neu)]
    [InlineData(Anlagenart.Bestand)]
    public void Neue_Anlage_ohne_Vorauswahl(Anlagenart art)
    {
        if (art == Anlagenart.Neu)
        {
            _t.LegeNeue();
        }
        else
        {
            _t.LegeNeue(bestand: true);
        }

        var m = _t.Haupt.Gewaehlt!;
        Assert.DoesNotContain(m.Modelle, w => w.Gewaehlt);
        Assert.Equal(0, m.Module);
        Assert.False(m.ModellUnbekannt);
        Assert.Contains("Leistung laut Typenschild, Batteriemodul und Anzahl Module", m.Auswahlhinweis);
        m.WpText = "9600";
        PruefeGesperrt(m);

        m.Modelle.Single(w => w.Id == "lv-12").Gewaehlt = true;
        Assert.DoesNotContain(m.Batterien, w => w.Gewaehlt);
        Assert.Contains("Batteriemodul und Anzahl Module", m.Auswahlhinweis);
        PruefeGesperrt(m);

        m.MehrModuleCommand.Execute(null);
        Assert.Equal(1, m.Module);
        Assert.False(m.WenigerModuleCommand.CanExecute(null));
        Assert.EndsWith("Batteriemodul.", m.Auswahlhinweis);
        PruefeGesperrt(m);

        m.Batterien.Single(w => w.Id == "lv-5").Gewaehlt = true;
        Assert.Null(m.Auswahlhinweis);
        Assert.NotEmpty(m.Sollwerte);
        Assert.True(m.EinrichtungMoeglich);
        Assert.Equal(new Kern.Eckdaten("lv-12", "lv-5", 1, 9600, null, false, false),
            _t.Speicher.Alle().Single().Eckdaten);
    }

    private static void PruefeGesperrt(AnlageModell m)
    {
        Assert.Empty(m.Sollwerte);
        Assert.Empty(m.Schritte);
        Assert.False(m.EinrichtungMoeglich);
    }

    [Fact]
    public void Unvollstaendige_Auswahl_uebersteht_Neustart_und_Startseite()
    {
        _t.LegeNeue();
        var m = _t.Haupt.Gewaehlt!;
        m.WpText = "9600";
        m.Modelle.Single(w => w.Id == "lv-12").Gewaehlt = true;
        m.Batterien.Single(w => w.Id == "lv-16").Gewaehlt = true;

        _t.StarteNeu();

        var start = Assert.IsType<StartModell>(_t.Haupt.Inhalt);
        Assert.False(start.HatLaufende);
        Assert.Equal("Eckdaten fehlen noch", start.Gruppen.Single().Anlagen.Single().Zeile.Stand);
        m = _t.Oeffne(_t.Speicher.Alle().Single());
        Assert.Equal(("lv-12", "lv-16", 0), (m.Eckdaten.ModellId, m.Eckdaten.BatterieId, m.Eckdaten.Module));
        PruefeGesperrt(m);
    }

    // Bei Hochvolt gibt es nur ein Batteriemodul. Nach der Anzahl fragt die App trotzdem.
    [Fact]
    public void Einzige_Batterie_ist_keine_Vorauswahl()
    {
        _t.LegeNeue();
        var m = _t.Haupt.Gewaehlt!;

        m.Modelle.Single(w => w.Id == "hv-30").Gewaehlt = true;
        Assert.Equal("hv-5", m.Eckdaten.BatterieId);
        Assert.EndsWith("Anzahl Module.", m.Auswahlhinweis);
        m.Modelle.Single(w => w.Id == "lv-12").Gewaehlt = true;

        Assert.Equal("", m.Eckdaten.BatterieId);
        Assert.DoesNotContain(m.Batterien, w => w.Gewaehlt);
    }

    // Die 37 A der Anleitung gelten für 30 kW. Beim SUN-29.9K fragt die App.
    [Theory]
    [InlineData("de-CH")]
    [InlineData("de-DE")]
    public void Modell_29_9_kW_steht_mit_Punkt_da_und_fragt_nach_dem_Strom(string kultur)
    {
        var bisher = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(kultur);
            var m = _t.Oeffne(_t.Lege(new Eckdaten("hv-29.9", "hv-5", 8, 28000, 0.92m, false, false)));

            Assert.Equal("29.9\u00a0kW", m.Modelle.Single(w => w.Gewaehlt).Titel);
            Assert.Equal("29.9\u00a0kW", m.SchemaLeistung);
            Assert.True(m.EinrichtungMoeglich);
            var satz = new DeyeModul().Berechne(m.Eckdaten);
            Assert.Equal(RegelStatus.Offen, satz.Werte.Single(w => w.Id == "batterie.ladestrom").Status);
        }
        finally
        {
            CultureInfo.CurrentCulture = bisher;
        }
    }

    [Fact]
    public void Anderes_Modell_ohne_weitere_Auswahl()
    {
        _t.LegeNeue();
        var m = _t.Haupt.Gewaehlt!;

        m.Modelle.Single(w => w.Id == AnlageModell.AnderesModell).Gewaehlt = true;

        Assert.True(m.ModellUnbekannt);
        Assert.Null(m.Auswahlhinweis);
        PruefeGesperrt(m);
    }

    [Fact]
    public void Gueltige_Eingaben_ueberstehen_einen_Neustart()
    {
        var id = _t.Lege().Id;
        var m = _t.Oeffne(_t.Speicher.Alle().Single());
        m.Name = "Hof Vorlage";
        m.Ort = "Hinwil";
        m.WpText = "12'400";
        m.Seriennummer = "TEST-1";
        m.Firmware = "1.2";
        m.Geraetetyp = "SUN-12K";
        m.MehrModuleCommand.Execute(null);
        m.Generator = true;
        m.WeitererWechselrichter = true;

        _t.StarteNeu();

        var a = _t.Speicher.Alle().Single();
        Assert.Equal((id, "Hof Vorlage", "Hinwil", "TEST-1", "1.2", "SUN-12K"),
            (a.Id, a.Name, a.Ort, a.Seriennummer, a.Firmware, a.Geraetetyp));
        Assert.Equal(new Kern.Eckdaten("lv-12", "lv-5", 5, 12400, 0.92m, true, true), a.Eckdaten);
    }

    [Fact]
    public void Eigener_Strom_ueber_der_Empfehlung_bekommt_Hinweis_und_wird_gespeichert()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { Module = 3 });
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        Assert.False(zeile.HatHinweis);

        zeile.Eingabe = "240";
        Assert.Contains("Deye empfiehlt 0.5 C, also 150 A", zeile.Hinweis);
        zeile.Uebernimm();

        Assert.Null(zeile.Fehler);
        Assert.True(zeile.HatHinweis);
        Assert.Equal("240", _t.Speicher.Istwerte(anlage.Id).Single().Wert);
        Assert.Contains("150 A", _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge").Hinweis);

        zeile.Eingabe = "150";
        Assert.False(zeile.HatHinweis);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("9.6")]
    [InlineData("-9600")]
    [InlineData("0")]
    [InlineData("99999999999999")]
    public void Ungueltige_Leistung_bleibt_ungespeichert(string text)
    {
        var m = _t.Oeffne(_t.Lege());

        m.WpText = text;

        Assert.NotNull(m.WpFehler);
        Assert.Equal(9600, _t.Speicher.Alle().Single().Eckdaten.Wp);
        Assert.False(m.EinrichtungMoeglich);
        Assert.NotNull(_t.Haupt.Ungespeichert);
    }

    [Fact]
    public void Ohne_Leistung_startet_keine_Einrichtung()
    {
        var m = _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { Wp = 0 }));
        Assert.False(m.WeiterCommand.CanExecute(null));
        Assert.DoesNotContain(_t.Haupt.Reiter, r => r.Id == ReiterId.Einrichtung);

        m.WpText = "9600";

        Assert.Equal("Einrichtung starten", m.WeiterText);
        m.WeiterCommand.Execute(null);
        Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
    }

    // Datenträger voll, Datei gesperrt und Ähnliches: Die Eingabe bleibt stehen und lässt sich nochmals speichern.
    [Fact]
    public void Fehlgeschlagenes_Speichern_faellt_auf()
    {
        var m = _t.Oeffne(_t.Lege());
        Sql("ALTER TABLE anlagen RENAME TO weg");

        m.Ort = "Uster";
        m.UebernimmEingaben();

        Assert.StartsWith("Nicht gespeichert: ", m.Speicherfehler);
        Assert.NotNull(_t.Haupt.Ungespeichert);
        Assert.Equal("Uster", m.Ort);

        Sql("ALTER TABLE weg RENAME TO anlagen");
        m.NochmalsSpeichernCommand.Execute(null);
        Assert.Null(_t.Haupt.Ungespeichert);
        Assert.Equal("Uster", _t.Speicher.Alle().Single().Ort);
    }

    private void Sql(string sql)
    {
        using var verbindung = new SqliteConnection($"Data Source={_t.Pfad};Pooling=False");
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = sql;
        befehl.ExecuteNonQuery();
    }

    [Fact]
    public void Leerer_Name_behaelt_den_alten()
    {
        var m = _t.Oeffne(_t.Lege());

        m.Name = " ";
        m.Ort = "Uster";
        m.UebernimmEingaben();

        var a = _t.Speicher.Alle().Single();
        Assert.Equal(("Haus Beispiel", "Uster"), (a.Name, a.Ort));
        Assert.NotNull(m.NameFehler);
    }

    [Fact]
    public void Geaenderte_Eckdaten_warnen_und_loeschen_nichts()
    {
        var anlage = _t.Lege(erledigt: 4);
        var m = _t.Oeffne(anlage);
        Assert.Null(m.Aenderungswarnung);

        m.WenigerModuleCommand.Execute(null);
        m.WenigerModuleCommand.Execute(null);

        Assert.Contains("2 Batterie einstellen, 3 Netzladung einschalten", m.Aenderungswarnung);
        Assert.DoesNotContain("Sperre aufheben", m.Aenderungswarnung);
        Assert.Equal(4, _t.Speicher.Schritte(anlage.Id).Count(s => s.Value == Schrittstand.Erledigt));

        // Die Warnung bleibt nach einem Neustart und geht erst mit den alten Eckdaten weg.
        _t.StarteNeu();
        m = _t.Oeffne(anlage);
        Assert.NotNull(m.Aenderungswarnung);
        m.MehrModuleCommand.Execute(null);
        m.MehrModuleCommand.Execute(null);
        Assert.Null(m.Aenderungswarnung);
    }

    [Fact]
    public void Neu_bestaetigter_Schritt_faellt_aus_der_Warnung()
    {
        var anlage = _t.Lege(erledigt: 3);
        var m = _t.Oeffne(anlage);
        m.WenigerModuleCommand.Execute(null);

        new Nachpruefung(_t.Haupt.Dienste.Einstellungen).Bestaetigt(anlage.Id, m.Schritte.Single(s => s.Id == "batterie"),
            Auswahl.Berechne(new DeyeModul(), m.Eckdaten), _t.Speicher.Schritte(anlage.Id));
        m.Aktualisiere();

        Assert.DoesNotContain("Batterie einstellen", m.Aenderungswarnung);
        Assert.Contains("Netzladung einschalten", m.Aenderungswarnung);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-20")]
    [InlineData("300")]
    public void Unmoeglicher_Strom_wird_abgelehnt(string text)
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" });
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "180";
        zeile.Uebernimm();

        zeile.Eingabe = text;
        zeile.Uebernimm();

        Assert.Contains("Gespeichert bleibt 180", zeile.Fehler);
        Assert.Equal("180", _t.Speicher.Istwerte(anlage.Id).Single().Wert);
        Assert.NotNull(_t.Haupt.Ungespeichert);
    }

    [Fact]
    public void Gespeicherter_Istwert_steht_wieder_im_Feld()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" });
        _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge").Eingabe = "180";
        _t.Haupt.UebernimmEingaben();

        _t.StarteNeu();

        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        Assert.Equal("180", zeile.Eingabe);
        Assert.Equal("offen", zeile.Wert);
    }

    [Fact]
    public void Unbestaetigte_Kapazitaet_ist_offen()
    {
        var m = _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { BatterieId = "lv-16" }));

        var zeile = m.Sollwerte.Single(z => z.Feld == "Batt Capacity");

        Assert.True(zeile.IstOffen);
        Assert.Contains("1256\u00a0Ah, noch nicht bestätigt", zeile.Rechnung);
    }

    // Jeder offene Wert, den ein Schritt einstellt, muss in der Tabelle stehen.
    [Fact]
    public void Kein_offener_Wert_fehlt()
    {
        var modul = _t.Haupt.Dienste.Modul;
        foreach (var modell in modul.Modelle)
        {
            foreach (var batterie in modul.Batterien.Where(b => b.Art == modell.Art))
            {
                var e = new Kern.Eckdaten(modell.Id, batterie.Id, 3, 9600, null, true, true);
                var felder = modul.Schritte(e).SelectMany(s => s.Felder).Select(f => f.SollwertId).ToHashSet();
                var offen = modul.Berechne(e).Werte
                    .Where(w => (w.Wert is null || w.Status == Kern.RegelStatus.Offen) && felder.Contains(w.Id))
                    .Select(w => w.Id);
                var m = new AnlageModell(_t.Haupt, _t.Lege(e, modell.Id + batterie.Id));
                Assert.Equal(offen.Order(), m.Sollwerte.Where(z => z.IstOffen).Select(z => z.Inhalt.Offen!.Id).Order());
                Assert.Equal(modul.Berechne(e).Hinweise, m.Hinweise);
            }
        }
    }

    [Fact]
    public void Batteriewahl_ueberlebt_den_Wechsel_auf_Hochvolt()
    {
        var m = _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { BatterieId = "lv-16" }));

        m.Modelle.Single(w => w.Id == "hv-30").Gewaehlt = true;
        Assert.Equal("hv-5", m.Eckdaten.BatterieId);
        Assert.False(m.HatBatteriewahl);
        m.Modelle.Single(w => w.Id == "lv-15").Gewaehlt = true;

        Assert.Equal("lv-16", m.Eckdaten.BatterieId);
        Assert.Equal("lv-16", _t.Speicher.Alle().Single().Eckdaten.BatterieId);
    }
}
