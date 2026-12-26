using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Data.Sqlite;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

// Fälle aus der letzten Durchsicht: Die App darf nirgends «fertig» oder «gesichert» sagen, wenn es nicht stimmt.
public sealed class DurchsichtTests : IDisposable
{
    private static readonly Eckdaten Fuenfzehn = Testumgebung.Zwoelf with { ModellId = "lv-15" };

    private readonly Testuhr _uhr = new();
    private readonly Testtresor _tresor = new();
    private readonly Testumgebung _t;

    public DurchsichtTests() => _t = new Testumgebung(uhr: _uhr, tresor: _tresor);

    public void Dispose() => _t.Dispose();

    private Backupdienst Backup => _t.Haupt.Backup;

    private EinrichtungModell Einrichtung(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Einrichtung);
        return Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
    }

    private static Feldeingabe Feld(EinrichtungModell m, string name) => m.Aktuell.Felder.Single(f => f.Name == name);

    // Der Laptop hat ein Backup, dann geht die Datenbank kaputt. Auch von der Fehlerseite aus geht es zurück.
    [AvaloniaFact]
    public async Task Beschaedigte_Datenbank_aus_einem_Backup_wiederherstellen()
    {
        _t.Lege(name: "Eins");
        var zwei = _t.Lege(name: "Zwei");
        var foto = _t.Haupt.Dienste.Fotos.Importiere(zwei.Id, "netzcode",
            Testbild.Schreibe(_t.Ordner, "foto.jpg", SkiaSharp.SKColors.SteelBlue));
        File.Delete(_t.Haupt.Dienste.Fotos.Pfad(foto));
        _tresor.Passwort = SicherungAnsichtTests.Passwort;
        var ziel = Directory.CreateDirectory(Path.Combine(_t.Ordner, "Stick")).FullName;
        Backup.SetzeZielordner(ziel);
        Backup.Lade();
        await Backup.Sichere();
        var datei = Backup.Stand.Pfad!;
        _t.Haupt.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_t.Pfad + "-wal");
        File.WriteAllText(_t.Pfad, "Das ist keine Datenbank mehr, sondern irgendein Text.");

        var fenster = new Hauptfenster(() => Anwendungsstart.Starte(_t.Pfad, _t.Register, uhr: _uhr, tresor: _ => _tresor));
        fenster.Show();
        Testumgebung.Ruhe();
        try
        {
            var m = Assert.IsType<StartfehlerModell>(fenster.DataContext).Rettung!;
            m.Dialoge = new Testdialoge { Sicherung = datei };
            fenster.Knopf("Aus einem Backup wiederherstellen").Command!.Execute(null);
            await SicherungAnsichtTests.Warte(() => m.FragtPasswort);

            m.Dateipasswort = "ganz falsch";
            fenster.Knopf("Sicherung öffnen").Command!.Execute(null);
            await SicherungAnsichtTests.Warte(() => m.Wiederherstellungsfehler is not null);
            Assert.Null(m.Bestaetigung);

            m.Dateipasswort = SicherungAnsichtTests.Passwort;
            fenster.Knopf("Sicherung öffnen").Command!.Execute(null);
            await SicherungAnsichtTests.Warte(() => m.Bestaetigung is not null);
            Assert.Contains("Stand vom 15.06.2026, 12:00 wiederherstellen?", fenster.Texte());
            Assert.Contains(fenster.Texte(), x => x.Contains("2 Anlagen") && x.Contains("1 Foto fehlt"));
            Assert.StartsWith("Das ist keine Datenbank", await File.ReadAllTextAsync(_t.Pfad, TestContext.Current.CancellationToken));

            fenster.Knopf("Stand wiederherstellen").Command!.Execute(null);
            await SicherungAnsichtTests.Warte(() => fenster.DataContext is HauptModell);
            var haupt = (HauptModell)fenster.DataContext!;
            Assert.Equal(["Eins", "Zwei"], haupt.Dienste.Anlagen.Alle().Select(a => a.Name));
            Assert.Contains("wiederhergestellt", haupt.Meldung);
            // Die beschädigte Datei bleibt als Kopie, vielleicht lässt sich daraus noch etwas retten.
            Assert.Contains(Directory.GetFiles(Path.Combine(_t.Ordner, "vor-wiederherstellung"), "daten.db", SearchOption.AllDirectories),
                p => File.ReadAllText(p).StartsWith("Das ist keine Datenbank", StringComparison.Ordinal));
        }
        finally
        {
            fenster.Close();
        }
    }

    [AvaloniaFact]
    public async Task Gescheitertes_Wiederherstellen_bleibt_auf_der_Fehlerseite()
    {
        await Richte();
        var datei = Backup.Stand.Pfad!;
        _t.Haupt.Dispose();
        SqliteConnection.ClearAllPools();
        File.WriteAllText(_t.Pfad, "Das ist keine Datenbank mehr, sondern irgendein Text.");
        var fenster = new Hauptfenster(() => Anwendungsstart.Starte(_t.Pfad, _t.Register, uhr: _uhr, tresor: _ => _tresor));
        fenster.Show();
        var alt = Assert.IsType<StartfehlerModell>(fenster.DataContext);
        alt.Rettung!.Dialoge = new Testdialoge { Sicherung = datei };
        alt.Rettung.AndereDateiCommand.Execute(null);
        await SicherungAnsichtTests.Warte(() => alt.Rettung.FragtPasswort);
        alt.Rettung.Dateipasswort = SicherungAnsichtTests.Passwort;
        alt.Rettung.DateipasswortPruefenCommand.Execute(null);
        await SicherungAnsichtTests.Warte(() => alt.Rettung.Bestaetigung is not null);
        File.Delete(datei);

        alt.Rettung.BestaetigenCommand.Execute(null);
        await SicherungAnsichtTests.Warte(() => fenster.DataContext is StartfehlerModell neu && neu.Einzelheiten.Contains("ist nicht da"));

        Assert.NotNull(((StartfehlerModell)fenster.DataContext!).Rettung!.StelleWiederHer);
        Assert.Contains("Aus einem Backup wiederherstellen", fenster.Sichtbar<Button>().Select(k => k.Content));
        fenster.Close();
    }

    private static SollwertZeile Zeile(AnlageModell m, string name) => m.Sollwerte.First(z => z.Feld == name);

    private void Gelesen(Anlage anlage, string id, string wert) => _t.Speicher.SpeichereIstwert(
        new Istwert(anlage.Id, id, wert, _t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));

    private void BestaetigeAlle(Anlage anlage)
    {
        Einrichtung(anlage);
        for (var i = 0; _t.Haupt.Inhalt is EinrichtungModell m; i++)
        {
            Assert.True(i < 20, m.Aktuell.Fehler);
            foreach (var feld in m.Aktuell.Felder.Where(f => f.IstOffen))
            {
                feld.Eingabe = "20";
            }

            m.Bestaetige();
        }
    }

    private void Sql(string sql)
    {
        using var verbindung = new SqliteConnection($"Data Source={_t.Pfad};Pooling=False");
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = sql;
        befehl.ExecuteNonQuery();
    }

    private async Task Richte()
    {
        var ziel = Directory.CreateDirectory(Path.Combine(_t.Ordner, "Stick")).FullName;
        _tresor.Passwort = SicherungAnsichtTests.Passwort;
        _t.Haupt.Dienste.Einstellungen.Setze(Sicherung.SchluesselZielordner, ziel);
        Backup.Lade();
        await Backup.Sichere();
        Assert.Null(Backup.Stand.Fehler);
        await SicherungAnsichtTests.Warte(() => _t.Haupt.Sicherung.Gesichert);
    }

    // «Stimmt noch» schreibt denselben Wert mit neuer Zeit und räumt den Eckdatenwechsel auf.
    [AvaloniaFact]
    public async Task Bestaetigungen_gelten_erst_mit_dem_naechsten_Backup_als_gesichert()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        PruefungTests.FuelleRichtig((PruefungModell)_t.Haupt.Inhalt!);
        _t.Oeffne(anlage).WenigerModuleCommand.Execute(null);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        await Richte();

        ((PruefungModell)_t.Haupt.Inhalt!).Felder.First(f => f.Nochmals).StimmtNochCommand.Execute(null);
        Backup.VergleicheDaten();

        await SicherungAnsichtTests.Warte(() => Backup.Daten == Datenlage.Geaendert);
        Assert.False(_t.Haupt.Sicherung.Gesichert);
    }

    [AvaloniaTheory]
    [InlineData("eckdatenwechsel.x", true)]
    [InlineData("nachpruefung.x", true)]
    [InlineData("pruefentscheide.x", true)]
    [InlineData("sicherung.x", false)]
    public async Task Jede_Einstellung_der_Anlagen_zaehlt_fuer_das_Backup(string schluessel, bool geaendert)
    {
        _t.Lege();
        await Richte();

        _t.Haupt.Dienste.Einstellungen.Setze(schluessel, "neu");
        Backup.Vergleiche(vonVorn: true);

        await SicherungAnsichtTests.Warte(() => Backup.Daten != Datenlage.Unbekannt && Backup.Ziel != Ziellage.Unbekannt);
        Assert.Equal(geaendert ? Datenlage.Geaendert : Datenlage.Aktuell, Backup.Daten);
    }

    [AvaloniaFact]
    public void Nochmals_zu_pruefende_Schritte_sind_nicht_fertig()
    {
        var anlage = _t.Lege();
        BestaetigeAlle(anlage);
        Assert.Equal("Zum Protokoll", _t.Oeffne(anlage).WeiterText);

        _t.Haupt.Gewaehlt!.WenigerModuleCommand.Execute(null);
        _t.Haupt.Gewaehlt!.WenigerModuleCommand.Execute(null);
        var m = _t.Haupt.Gewaehlt!;
        Assert.Equal("Einrichtung fortsetzen", m.WeiterText);

        // Auch nach einem Neustart.
        _t.StarteNeu();
        var zeile = _t.Haupt.Anlagen.Single();
        Assert.Equal("2 Schritte nochmals prüfen", zeile.Stand);
        Assert.False(zeile.Fortschritt.Fertig);
        Assert.Equal("batterie", zeile.Fortschritt.Aktuell!.Id);
        Assert.Equal(2, zeile.Fortschritt.Zellen.Count(z => !z.Erledigt));

        var start = Assert.IsType<StartModell>(_t.Haupt.Inhalt);
        Assert.Contains("2 Schritte nochmals prüfen", _t.Zeige().Texte());
        start.FortsetzenCommand.Execute(null);
        var e = Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
        Assert.Equal("batterie", e.Aktuell.Id);
        e.Bestaetige();
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.Equal("1 Schritt nochmals prüfen", _t.Haupt.Anlagen.Single().Stand);

        // Ein unlesbarer Eintrag gibt keine Entwarnung, auch nicht in der Liste und im Protokoll.
        _t.Haupt.Dienste.Einstellungen.Setze($"nachpruefung.{anlage.Id:D}", "{kaputt");
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.Equal("11 Schritte nochmals prüfen", _t.Haupt.Anlagen.Single().Stand);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Protokoll);
        Assert.False(_t.Haupt.Inhalt is AbschlussModell { HatOffenes: false });
        Einrichtung(anlage).Bestaetige();
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.Equal("10 Schritte nochmals prüfen", _t.Haupt.Anlagen.Single().Stand);
    }

    // Eine neue Version der App kann einen Sollwert ändern oder erst bestätigen, bei denselben Eckdaten.
    [Theory]
    [InlineData("50", RegelStatus.Bestaetigt)]
    [InlineData("240", RegelStatus.Offen)]
    [InlineData("240", RegelStatus.Bestaetigt)]
    public void Neue_Regeln_verlangen_eine_neue_Bestaetigung(string wert, RegelStatus status)
    {
        var anlage = _t.Lege();
        BestaetigeAlle(anlage);
        var modul = new DeyeModul();
        var alt = Auswahl.Berechne(modul, anlage.Eckdaten);
        Assert.Equal("240", alt.Werte.Single(w => w.Id == "batterie.ladestrom").Wert);
        var neu = alt with
        {
            Regelversion = "neu",
            Werte = [.. alt.Werte.Select(w => w.Id == "batterie.ladestrom" ? w with { Wert = wert, Status = status } : w)],
        };

        var betroffen = new Nachpruefung(_t.Haupt.Dienste.Einstellungen).Betroffen(anlage.Id,
            Auswahl.Schritte(modul, anlage.Eckdaten), neu, _t.Speicher.Schritte(anlage.Id)).Select(s => s.Id);

        Assert.Equal((wert, status) == ("240", RegelStatus.Bestaetigt) ? [] : ["batterie"], betroffen);
    }

    // 40 A ab Werk sind keine Empfehlung: Der Wert steht nur daneben.
    [AvaloniaFact]
    public void Ausgelesener_Wert_ist_kein_Vorschlag()
    {
        var anlage = _t.Lege(Fuenfzehn, erledigt: 1);
        Gelesen(anlage, "batterie.ladestrom", "40");
        Gelesen(anlage, "batterie.entladestrom", "40");
        Assert.Equal("", Zeile(_t.Oeffne(anlage), "Max A Charge").Eingabe);
        var m = Einrichtung(anlage);
        Assert.Equal("batterie", m.Aktuell.Id);
        var feld = Feld(m, "Max A Charge");
        Assert.Equal(("", "offen"), (feld.Eingabe, feld.Anzeigewert));
        var fenster = _t.Zeige();
        Assert.Contains(fenster.Texte(), x => x.StartsWith("Am Gerät steht 40 A", StringComparison.Ordinal));

        // Ohne Eingabe geht es nicht weiter, und gemerkt ist nichts.
        m.Bestaetige();
        Assert.Equal("batterie", m.Aktuell.Id);
        Assert.Empty(_t.Haupt.Dienste.Vorgaben.Alle());

        // Ein Klick übernimmt ihn, der andere ist getippt.
        fenster.Sichtbar<Button>().First(k => AutomationProperties.GetName(k)?.Contains("Am Gerät steht") == true)
            .Command!.Execute(null);
        Assert.Equal("40", feld.Eingabe);
        Feld(m, "Max A Discharge").Eingabe = "200";
        m.Bestaetige();
        Assert.Equal(["200", "40"], _t.Haupt.Dienste.Vorgaben.Alle().Select(v => v.Wert));
        Assert.All(_t.Speicher.Istwerte(anlage.Id), i => Assert.Equal(Herkunft.Abgetippt, i.Herkunft));
    }

    // Die neue Leistung zeigt eine Warnung und schiebt alles nach unten. Der Klick trifft trotzdem.
    [AvaloniaFact]
    public void Klick_nach_neuer_Leistung_geht_nicht_verloren()
    {
        var anlage = _t.Lege();
        BestaetigeAlle(anlage);
        _t.Oeffne(anlage);
        var fenster = _t.Zeige(hoehe: 1400);
        var wp = fenster.Sichtbar<TextBox>().Single(b => AutomationProperties.GetName(b) == "Solarmodule in Wp");
        wp.Focus();
        wp.SelectAll();
        fenster.KeyTextInput("12000");
        Testumgebung.Ruhe();

        var weiter = fenster.Finde<Button>("Weiter");
        weiter.BringIntoView();
        Testumgebung.Ruhe();
        var ort = weiter.TranslatePoint(new Point(20, 5), fenster)!.Value;
        fenster.MouseDown(ort, MouseButton.Left);
        Testumgebung.Ruhe();
        fenster.MouseUp(ort, MouseButton.Left);
        Testumgebung.Ruhe();

        Assert.Equal(12000, _t.Speicher.Alle().Single().Eckdaten.Wp);
        Assert.NotNull(_t.Haupt.Gewaehlt!.Aenderungswarnung);
        Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
    }

    [AvaloniaFact]
    public void Klick_auf_eine_leere_Stelle_speichert_weiterhin()
    {
        var anlage = _t.Lege();
        _t.Oeffne(anlage);
        var fenster = _t.Zeige();
        var ort = fenster.Finde<TextBox>("Ort");
        ort.Focus();
        ort.SelectAll();
        fenster.KeyTextInput("Uster");
        fenster.MouseDown(new Point(3, 500), MouseButton.Left);
        fenster.MouseUp(new Point(3, 500), MouseButton.Left);
        Testumgebung.Ruhe();

        Assert.Equal("Uster", _t.Speicher.Alle().Single().Ort);
    }

    // Eingestellt ohne bestätigten Sollwert ist erledigt, aber nicht «alles bereit».
    [Fact]
    public void Abschluss_nennt_offene_Sollwerte_und_unlesbare_Typenschilder()
    {
        var anlage = _t.Lege(Fuenfzehn);
        BestaetigeAlle(anlage);
        var foto = _t.Haupt.Dienste.Fotos.Importiere(anlage.Id, "typenschild-batterie",
            Testbild.Schreibe(_t.Ordner, "schild.jpg", SkiaSharp.SKColors.SteelBlue));
        File.Delete(_t.Haupt.Dienste.Fotos.Pfad(foto));

        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Protokoll);
        var a = Assert.IsType<AbschlussModell>(_t.Haupt.Inhalt);

        Assert.Contains(a.OffenePunkte, p => p.Titel == "Batterie einstellen"
            && p.Text.Replace('\u00a0', ' ') == "Kein Sollwert für Max A Charge, von Hand 20 A");
        Assert.Contains(a.OffenePunkte, p => p.Titel == "Typenschild Batterie" && p.Text == "Foto nicht darstellbar");
        Assert.NotEqual("Bereit zum Speichern", a.Titel);
        a.OffenePunkte.Single(p => p.Titel == "Typenschild Batterie").Oeffne.Execute(null);
        Assert.IsType<AnlageModell>(_t.Haupt.Inhalt);
    }

    [Theory]
    [InlineData("firmware", "180")]
    [InlineData("modell", "")]
    [InlineData("batterie", "")]
    [InlineData("module", "")]
    [InlineData("wp", "")]
    public void Getippter_offener_Wert_gilt_bis_sich_die_Eckdaten_aendern(string was, string erwartet)
    {
        var anlage = _t.Lege(Fuenfzehn with { BatterieId = "lv-16" }, erledigt: 1);
        var m = _t.Oeffne(anlage);
        Zeile(m, "Max A Charge").Eingabe = "180";
        m.UebernimmEingaben();
        _uhr.Vor(TimeSpan.FromMinutes(1));
        switch (was)
        {
            case "firmware":
                m.Firmware = "1.2.3";
                break;
            case "modell":
                m.Modelle.Single(w => w.Id == "lv-12").Gewaehlt = true;
                break;
            case "batterie":
                m.Batterien.Single(w => w.Id == "lv-5").Gewaehlt = true;
                break;
            case "module":
                m.MehrModuleCommand.Execute(null);
                break;
            default:
                m.WpText = "12000";
                break;
        }

        m.UebernimmEingaben();

        var feld = Feld(Einrichtung(anlage), "Max A Charge");
        Assert.Equal(erwartet, feld.Eingabe);
    }

    [AvaloniaFact]
    public async Task Stick_spaeter_eingesteckt_sichert_noch_am_selben_Tag()
    {
        _t.Lege();
        await Richte();
        var ziel = Backup.Zielordner!;
        _uhr.Vor(TimeSpan.FromDays(1));
        Directory.Move(ziel, ziel + "-weg");
        Backup.Pruefe();
        await SicherungAnsichtTests.Warte(() => !Backup.Laeuft && Backup.Ziel == Ziellage.NichtErreichbar);
        Assert.Equal("Sicherung fehlgeschlagen", _t.Haupt.Sicherung.Text);

        // Solange er fehlt, geschieht nichts.
        var laeufe = 0;
        var echt = Backup.Erstelle;
        Backup.Erstelle = (o, p) =>
        {
            Interlocked.Increment(ref laeufe);
            return echt(o, p);
        };
        Minute();
        await SicherungAnsichtTests.Warte(() => !Backup.Laeuft);
        Assert.Equal(0, laeufe);

        Directory.Move(ziel + "-weg", ziel);
        Minute();
        await SicherungAnsichtTests.Warte(() => laeufe == 1 && _t.Haupt.Sicherung.Gesichert);

        void Minute()
        {
            Backup.Pruefe();
            Backup.Vergleiche();
        }
    }

    // Klappt auch der zweite Versuch nicht, bleibt es für heute dabei.
    [AvaloniaFact]
    public async Task Nach_dem_Einstecken_nur_ein_weiterer_Versuch()
    {
        await Richte();
        var ziel = Backup.Zielordner!;
        _uhr.Vor(TimeSpan.FromDays(1));
        var laeufe = 0;
        Backup.Erstelle = (_, _) =>
        {
            Interlocked.Increment(ref laeufe);
            return new SicherungsErgebnis(false, null, 0, "Test");
        };

        for (var i = 0; i < 3; i++)
        {
            Directory.Move(ziel, ziel + "-weg");
            Backup.Vergleiche();
            await SicherungAnsichtTests.Warte(() => Backup.Ziel == Ziellage.NichtErreichbar);
            Backup.Pruefe();
            await SicherungAnsichtTests.Warte(() => !Backup.Laeuft && Backup.Ziel == Ziellage.NichtErreichbar);
            Directory.Move(ziel + "-weg", ziel);
            Backup.Vergleiche();
            await SicherungAnsichtTests.Warte(() => !Backup.Laeuft && Backup.Ziel == Ziellage.Da);
        }

        Assert.Equal(2, laeufe);
    }

    [AvaloniaFact]
    public void Offener_Wert_laesst_sich_leeren()
    {
        var anlage = _t.Lege(Fuenfzehn);
        BestaetigeAlle(anlage);
        var m = _t.Oeffne(anlage);
        var zeile = Zeile(m, "Max A Charge");

        zeile.Eingabe = "";
        Assert.Contains(_t.Speicher.Istwerte(anlage.Id), i => i.SollwertId == "batterie.ladestrom");
        m.UebernimmEingaben();

        Assert.DoesNotContain(_t.Speicher.Istwerte(anlage.Id), i => i.SollwertId == "batterie.ladestrom");
        Assert.Null(zeile.Fehler);
        Assert.Null(m.Ungespeichert);
        Assert.Equal("Wert gelöscht", zeile.Zustand);

        // Ohne Wert ist der Schritt nicht mehr eingestellt.
        Assert.Equal("Einrichtung fortsetzen", m.WeiterText);
        Assert.Equal("batterie", Einrichtung(anlage).Aktuell.Id);
        Assert.Equal("", Zeile(_t.Oeffne(anlage), "Max A Charge").Eingabe);
    }

    [Fact]
    public void Schritt_ist_gespeichert_auch_wenn_das_Merken_scheitert()
    {
        var anlage = _t.Lege(Fuenfzehn, erledigt: 1);
        var m = Einrichtung(anlage);
        Feld(m, "Max A Charge").Eingabe = Feld(m, "Max A Discharge").Eingabe = "180";
        Sql("CREATE TRIGGER voll BEFORE INSERT ON vorgaben BEGIN SELECT RAISE(ABORT, 'Platte voll'); END");

        m.Bestaetige();

        Assert.Equal(Schrittstand.Erledigt, _t.Speicher.Schritte(anlage.Id)["batterie"]);
        Assert.Equal("netzladung", m.Aktuell.Id);
        Assert.Null(m.Aktuell.Fehler);
        Assert.Contains("gespeichert", _t.Haupt.Meldung);
        Assert.DoesNotContain("Nicht gespeichert", _t.Haupt.Meldung);
        Assert.Contains("nicht gemerkt", _t.Haupt.Meldung);
        Assert.Contains("Platte voll", _t.Haupt.Meldung);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0)]
    public void Einrichtung_rechnet_nur_mit_gespeicherten_Eckdaten(int module)
    {
        var anlage = _t.Lege(module == 0 ? Auswahl.Leer : Testumgebung.Zwoelf);
        var m = _t.Oeffne(anlage);
        Sql("CREATE TRIGGER zu BEFORE UPDATE ON anlagen BEGIN SELECT RAISE(ABORT, 'gesperrt'); END");
        if (module == 0)
        {
            m.Modelle.Single(w => w.Id == "lv-12").Gewaehlt = true;
            m.Batterien[0].Gewaehlt = true;
            m.WpText = "9600";
            m.UebernimmEingaben();
        }
        else
        {
            m.WenigerModuleCommand.Execute(null);
        }

        Assert.NotNull(m.Speicherfehler);
        _t.Haupt.OeffneReiter(ReiterId.Einrichtung);
        Assert.Same(m, _t.Haupt.Inhalt);
        Assert.NotNull(_t.Haupt.Rueckfrage);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);

        if (module == 0)
        {
            Assert.Equal(Auswahl.Leer, Assert.IsType<AnlageModell>(_t.Haupt.Inhalt).Eckdaten);
            return;
        }

        var e = Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
        e.Oeffne("batterie");
        Assert.Equal("400\u00a0Ah", Feld(e, "Batt Capacity").Anzeigewert);
    }
}
