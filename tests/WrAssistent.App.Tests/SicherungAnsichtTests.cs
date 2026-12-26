using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class SicherungAnsichtTests : IDisposable
{
    internal const string Passwort = "nur zum Testen 1";

    private readonly Testuhr _uhr = new();
    private readonly Testtresor _tresor = new();
    private readonly Testdialoge _dialoge = new();
    private readonly Testumgebung _t;
    private readonly string _ziel;

    public SicherungAnsichtTests()
    {
        _t = new Testumgebung(uhr: _uhr, tresor: _tresor);
        _ziel = Directory.CreateDirectory(Path.Combine(_t.Ordner, "Stick")).FullName;
        _dialoge.Ordner = _ziel;
        _t.Haupt.Dialoge = _dialoge;
    }

    public void Dispose() => _t.Dispose();

    private Backupdienst Backup => _t.Haupt.Backup;

    private SicherungModell Oeffne()
    {
        _t.Haupt.OeffneBereich(BereichId.Backup);
        return Assert.IsType<SicherungModell>(_t.Haupt.Inhalt);
    }

    // Wartet, ohne den Oberflächen-Faden zu blockieren.
    internal static async Task Warte(Func<bool> bis)
    {
        for (var i = 0; i < 2000 && !bis(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(bis(), "Das erwartete Ergebnis kam nicht.");
        Testumgebung.Ruhe();
    }

    private async Task Richte()
    {
        _tresor.Passwort = Passwort;
        _t.Haupt.Dienste.Einstellungen.Setze(Sicherung.SchluesselZielordner, _ziel);
        Backup.Lade();
        await Backup.Sichere();
        Assert.Null(Backup.Stand.Fehler);
    }

    // Die Zustände für die Bilder.
    internal static async Task Bereite(Testumgebung t, string name)
    {
        if (!name.StartsWith("backup", StringComparison.Ordinal))
        {
            return;
        }

        t.Lege();
        t.Lege(name: "Werkstatt Muster");
        var ziel = Directory.CreateDirectory(Path.Combine(t.Ordner, "Backup")).FullName;
        if (name != "backup-leer")
        {
            t.Haupt.Backup.MerkePasswort(Passwort);
            t.Haupt.Backup.SetzeZielordner(ziel);
            await t.Haupt.Backup.Sichere();
        }

        if (name == "backup-fehler")
        {
            t.Haupt.Backup.SetzeZielordner(ziel + "-weg");
            await t.Haupt.Backup.Sichere();
        }

        t.Haupt.OeffneBereich(BereichId.Backup);
        var m = (SicherungModell)t.Haupt.Inhalt!;
        if (name is "backup-gesichert" or "backup-rueckfrage")
        {
            await Warte(() => m.Titel == "Alle Anlagen sind gesichert");
        }

        if (name == "backup-rueckfrage")
        {
            m.Dateien[0].Wiederherstellen.Execute(null);
            await Warte(() => m.Bestaetigung is not null);
        }

        if (name == "backup-passwort")
        {
            m.PasswortAendernCommand.Execute(null);
            m.Passwort = Passwort;
            m.PasswortSpeichernCommand.Execute(null);
        }
    }

    private string[] Dateien() => Directory.GetFiles(_ziel, "*.wrsicherung");

    [AvaloniaFact]
    public async Task Sicherung_ehrlich()
    {
        await Richte();
        _uhr.Vor(TimeSpan.FromMinutes(5));
        Directory.Move(_ziel, _ziel + "-weg");
        var m = Oeffne();
        var fenster = _t.Zeige();

        m.JetztSichernCommand.Execute(null);
        await Warte(() => !Backup.Laeuft);

        Assert.Equal("Sicherung fehlgeschlagen", m.Titel);
        Assert.Contains(fenster.Texte(), x => x.Contains("Ist der Datenträger eingesteckt?"));
        Assert.Contains(fenster.Texte(), x => x.Contains("Letztes gelungenes Backup: heute, 12:00"));
        Assert.Equal(("Sicherung fehlgeschlagen", false), (_t.Haupt.Sicherung.Text, _t.Haupt.Sicherung.Gesichert));
        Assert.DoesNotContain(fenster.Texte(), x => x.Contains("gesichert", StringComparison.Ordinal) && x.StartsWith("Alle"));

        // Auch nach einem Neustart ist der Fehlschlag nicht vergessen.
        _t.StarteNeu();
        Assert.Equal("Sicherung fehlgeschlagen", _t.Haupt.Sicherung.Text);

        Directory.Move(_ziel + "-weg", _ziel);
        m = Oeffne();
        fenster = _t.Zeige();
        fenster.Knopf("Erneut versuchen").Command!.Execute(null);
        await Warte(() => !Backup.Laeuft && m.Titel == "Alle Anlagen sind gesichert");
        Assert.True(_t.Haupt.Sicherung.Gesichert);
        Assert.Equal("Backup heute, 12:05", _t.Haupt.Sicherung.Text);
    }

    [AvaloniaFact]
    public async Task Taeglich_beim_Start()
    {
        await Richte();
        Assert.Single(Dateien());

        // Am gleichen Tag ist nichts fällig.
        _t.StarteNeu();
        _t.Zeige();
        Assert.False(Backup.Laeuft);

        _uhr.Vor(TimeSpan.FromDays(1));
        _t.StarteNeu();
        Assert.Equal(("Backup gestern, 12:00", false), (_t.Haupt.Sicherung.Text, _t.Haupt.Sicherung.Gesichert));
        _t.Zeige();
        Assert.True(Backup.Laeuft);
        await Warte(() => !Backup.Laeuft);
        Assert.Equal(2, Dateien().Length);

        // Danach ruht es, bis das Datum wechselt, auch wenn die App offen bleibt.
        Backup.Pruefe();
        Assert.False(Backup.Laeuft);
        _uhr.Vor(TimeSpan.FromDays(1));
        Backup.Pruefe();
        Assert.True(Backup.Laeuft);
        await Warte(() => !Backup.Laeuft);
        Assert.Equal(3, Dateien().Length);
    }

    [AvaloniaFact]
    public async Task Fehlt_der_Stick_versucht_es_die_App_einmal_am_Tag()
    {
        await Richte();
        var laeufe = 0;
        Backup.Erstelle = (_, _) =>
        {
            Interlocked.Increment(ref laeufe);
            return new SicherungsErgebnis(false, null, 0, "Kein Datenträger");
        };
        _uhr.Vor(TimeSpan.FromDays(1));

        for (var i = 0; i < 3; i++)
        {
            Backup.Pruefe();
            await Warte(() => !Backup.Laeuft);
        }

        Assert.Equal(1, laeufe);
        Assert.Equal("Sicherung fehlgeschlagen", _t.Haupt.Sicherung.Text);
    }

    [AvaloniaFact]
    public async Task Nie_zwei_gleichzeitig()
    {
        await Richte();
        using var weiter = new ManualResetEventSlim();
        var laeufe = 0;
        Backup.Erstelle = (_, _) =>
        {
            Interlocked.Increment(ref laeufe);
            weiter.Wait(TimeSpan.FromSeconds(10));
            return new SicherungsErgebnis(false, null, 0, "Test");
        };
        var m = Oeffne();

        var erste = Backup.Sichere();
        var zweite = Backup.Sichere();
        Assert.Equal("Sicherung läuft …", _t.Haupt.Sicherung.Text);
        Assert.Equal("Sicherung läuft …", m.Titel);
        Assert.False(m.JetztSichernCommand.CanExecute(null));
        weiter.Set();
        await Task.WhenAll(erste, zweite);

        Assert.Equal(1, laeufe);
    }

    [AvaloniaFact]
    public async Task Erster_Start()
    {
        var fenster = _t.Zeige();
        Assert.Contains("Noch nicht gesichert", fenster.Texte());
        fenster.Knopf("Backup einrichten").Command!.Execute(null);
        Testumgebung.Ruhe();

        var m = Assert.IsType<SicherungModell>(_t.Haupt.Inhalt);
        Assert.Equal("Noch nicht gesichert", m.Titel);
        Assert.Contains(fenster.Texte(), x => x.Contains("Ein vergessenes Passwort kann niemand zurückholen"));
        Assert.Contains("Passwort", fenster.Texte());
        Assert.Contains("Zielordner", fenster.Texte());

        m.Passwort = "zu kurz";
        m.EinrichtenCommand.Execute(null);
        Assert.Equal("Das Passwort braucht mindestens 10 Zeichen.", m.Passwortfehler);
        Assert.NotNull(m.Ordnerfehler);
        m.Passwort = Passwort;
        m.Wiederholung = Passwort + "x";
        m.EinrichtenCommand.Execute(null);
        Assert.Equal("Die beiden Passwörter sind verschieden.", m.Passwortfehler);
        Assert.Null(_tresor.Passwort);
        Assert.False(Backup.IstEingerichtet);
        Assert.Empty(Dateien());

        m.Wiederholung = Passwort;
        await m.WaehleOrdnerCommand.ExecuteAsync(null);
        Assert.NotNull(m.Laufwerkwarnung);
        m.EinrichtenCommand.Execute(null);
        await Warte(() => !Backup.Laeuft && m.Titel == "Alle Anlagen sind gesichert");
        Assert.Equal((Passwort, "", ""), (_tresor.Passwort, m.Passwort, m.Wiederholung));
        Assert.Single(Dateien());
        Assert.DoesNotContain(fenster.Texte(), x => x.StartsWith("Noch nicht"));
    }

    // Ohne Backup bleibt die App voll nutzbar.
    [Fact]
    public void Ohne_Backup_geht_alles_weiter()
    {
        _t.LegeNeue();
        Assert.Single(_t.Speicher.Alle());
        Backup.Pruefe();
        Assert.False(Backup.Laeuft);
        Assert.Equal("Noch nicht gesichert", _t.Haupt.Sicherung.Text);
    }

    [AvaloniaFact]
    public async Task Neue_Aenderungen_gelten_nicht_als_gesichert()
    {
        var anlage = _t.Lege();
        await Richte();
        var m = Oeffne();
        await Warte(() => m.Titel == "Alle Anlagen sind gesichert");

        _t.Speicher.SetzeSchritt(anlage.Id, "sperre", Schrittstand.Erledigt);
        m = Oeffne();
        Assert.NotEqual("Alle Anlagen sind gesichert", m.Titel);
        await Warte(() => m.Titel == "Änderungen sind noch nicht gesichert");

        // Eine gelöschte Datei ist kein Backup mehr.
        await Backup.Sichere();
        File.Delete(Backup.Stand.Pfad!);
        m = Oeffne();
        await Warte(() => m.Titel == "Das letzte Backup ist nicht mehr da");
    }

    // Der Lauf endet erst, während die App schliesst. Sein Ergebnis darf nicht verschwinden.
    [AvaloniaTheory]
    [InlineData(true, "Backup unvollständig")]
    [InlineData(false, "Sicherung fehlgeschlagen")]
    public async Task Ergebnis_beim_Schliessen_geht_nicht_verloren(bool erfolg, string kopf)
    {
        await Richte();
        _uhr.Vor(TimeSpan.FromHours(1));
        using var weiter = new ManualResetEventSlim();
        var dienste = _t.Haupt.Dienste;
        Backup.Erstelle = (_, _) =>
        {
            weiter.Wait(TimeSpan.FromSeconds(10));
            if (!erfolg)
            {
                return new SicherungsErgebnis(false, null, 0, "Kein Datenträger");
            }

            dienste.Einstellungen.Setze(Sicherung.SchluesselLetzteSicherung, _uhr.GetUtcNow().ToString("O"));
            return new SicherungsErgebnis(true, Dateien()[0], 0, null, ["Ein Foto fehlt."]);
        };
        _ = Backup.Sichere();
        _ = Task.Run(async () =>
        {
            await Task.Delay(300);
            weiter.Set();
        }, TestContext.Current.CancellationToken);

        _t.StarteNeu();

        Assert.Equal((kopf, false), (_t.Haupt.Sicherung.Text, _t.Haupt.Sicherung.Gesichert));
    }

    // Die Sicherung hat ihre Zeit noch notiert, die Einzelheiten fehlen: Vielleicht gab es Warnungen.
    [AvaloniaFact]
    public async Task Backup_ohne_Einzelheiten_gibt_keine_Entwarnung()
    {
        await Richte();
        _uhr.Vor(TimeSpan.FromMinutes(5));
        _t.Haupt.Dienste.Einstellungen.Setze(Sicherung.SchluesselLetzteSicherung, _uhr.GetUtcNow().ToString("O"));
        _t.StarteNeu();

        var m = Oeffne();
        await Warte(() => m.Titel != "Stand wird geprüft …");
        Assert.Equal("Unklar, ob alles gesichert ist", m.Titel);
        Assert.False(_t.Haupt.Sicherung.Gesichert);

        // Beim Start holt die App das Backup gleich nach.
        _t.Zeige();
        await Warte(() => !Backup.Laeuft && _t.Haupt.Sicherung.Gesichert);
    }

    [AvaloniaFact]
    public async Task Neue_Aenderung_verlangt_ein_Backup()
    {
        var anlage = _t.Lege();
        await Richte();
        _t.Zeige();
        await Warte(() => _t.Haupt.Sicherung.Gesichert);

        var stand = new Geraetestand(Guid.NewGuid(), anlage.Id, _uhr.GetUtcNow(), "lv-15", "TEST000001", "1.5",
            new Dictionary<ushort, ushort> { [340] = 9000 });
        _t.Haupt.Dienste.Aenderungen.Beginne(stand, new Aenderung(Guid.NewGuid(), anlage.Id, stand.Id, "netz.maxsolar",
            "Max Solar Power", RegelStatus.Bestaetigt, 340, [9000], [8700], null, "9000 W", "8700 W", "",
            Schreibstand.Begonnen, "", _uhr.GetUtcNow(), null, null));
        Backup.VergleicheDaten();

        await Warte(() => _t.Haupt.Sicherung.Text == "Geändert seit dem Backup");
    }

    [AvaloniaFact]
    public async Task Kopfzeile_folgt_Daten_und_Zielordner()
    {
        var anlage = _t.Lege();
        await Richte();
        _t.Zeige();
        await Warte(() => _t.Haupt.Sicherung == new Sicherungsstand("Backup heute, 12:00", true));

        _t.Speicher.SetzeSchritt(anlage.Id, "sperre", Schrittstand.Erledigt);
        _t.Haupt.OeffneAnlage(anlage.Id);
        await Warte(() => _t.Haupt.Sicherung == new Sicherungsstand("Geändert seit dem Backup", false));

        _uhr.Vor(TimeSpan.FromMinutes(1));
        await Backup.Sichere();
        await Warte(() => _t.Haupt.Sicherung.Gesichert);

        // Ein Wert, der als Vorschlag für die nächste Anlage gemerkt ist, gehört auch dazu.
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "batterie.ladestrom", "180", _uhr.GetUtcNow()));
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        await Warte(() => _t.Haupt.Sicherung.Text == "Geändert seit dem Backup");

        _uhr.Vor(TimeSpan.FromMinutes(1));
        await Backup.Sichere();
        await Warte(() => _t.Haupt.Sicherung.Gesichert);
        Directory.Move(_ziel, _ziel + "-weg");
        var m = Oeffne();
        await Warte(() => _t.Haupt.Sicherung == new Sicherungsstand("Backup-Ordner nicht erreichbar", false));
        Assert.Equal("Der Backup-Ordner ist nicht erreichbar", m.Titel);

        Directory.Move(_ziel + "-weg", _ziel);
        File.Delete(Backup.Stand.Pfad!);
        m = Oeffne();
        await Warte(() => _t.Haupt.Sicherung == new Sicherungsstand("Letztes Backup fehlt", false));
        Assert.Equal("Das letzte Backup ist nicht mehr da", m.Titel);
    }

    [AvaloniaFact]
    public async Task Ohne_Vergleich_entsteht_das_Backup_trotzdem()
    {
        await Richte();
        using (var verbindung = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_t.Pfad};Pooling=False"))
        {
            verbindung.Open();
            using var befehl = verbindung.CreateCommand();
            befehl.CommandText = "ALTER TABLE vorgaben RENAME TO weg";
            befehl.ExecuteNonQuery();
        }

        var laeufe = 0;
        Backup.Erstelle = (_, _) =>
        {
            laeufe++;
            return new SicherungsErgebnis(true, Dateien()[0], 0, null);
        };
        await Backup.Sichere();
        var m = Oeffne();
        await Warte(() => m.Titel == "Unklar, ob alles gesichert ist");

        Assert.Equal(1, laeufe);
        Assert.Null(Backup.Stand.Fehler);
        Assert.False(_t.Haupt.Sicherung.Gesichert);
    }

    [AvaloniaFact]
    public async Task Fehler_der_Ordnerauswahl_steht_auf_der_Seite()
    {
        _t.Haupt.Dialoge = new Testdialoge { Wirft = new InvalidOperationException("Auswahl kaputt") };
        var m = Oeffne();

        await m.WaehleOrdnerCommand.ExecuteAsync(null);

        Assert.Contains("Auswahl kaputt", m.Ordnerfehler);
    }

    // Ohne Tresor gilt das Passwort nur für diese Sitzung. Ein Wiederherstellen beendet sie nicht.
    [AvaloniaFact]
    public async Task Wiederherstellen_behaelt_das_Passwort_und_nennt_fehlende_Fotos()
    {
        _tresor.Defekt = true;
        LegeMitFehlendemFoto();
        Backup.MerkePasswort(Passwort);
        Backup.SetzeZielordner(_ziel);
        await Backup.Sichere();
        var m = Oeffne();
        var fenster = _t.Zeige();
        await Warte(() => m.Dateien.Count == 1);
        m.Dateien[0].Wiederherstellen.Execute(null);
        await Warte(() => m.Bestaetigung is not null);
        Assert.Contains("1 Foto fehlt schon in der Sicherung", m.Bestaetigung!.Text);

        var alt = _t.Haupt;
        m.BestaetigenCommand.Execute(null);
        await Warte(() => fenster.DataContext is HauptModell neu && neu != alt);
        _t.Uebernimm();

        Assert.True(Backup.IstEingerichtet);
        Assert.True(Backup.PasswortNurSitzung);
        Assert.Contains("1 Foto fehlt schon in der Sicherung", _t.Haupt.Meldung);
    }

    [AvaloniaFact]
    public void Reste_einer_Wiederherstellung_stehen_beim_Start()
    {
        var arbeit = Directory.CreateDirectory(Path.Combine(_t.Ordner, "wiederherstellung-arbeit")).FullName;

        var fenster = _t.Zeige();

        Assert.Contains(fenster.Texte(), x => x.Contains(arbeit));
    }

    private void LegeMitFehlendemFoto()
    {
        var anlage = _t.Lege();
        var bild = Path.Combine(_t.Ordner, "test.png");
        File.WriteAllBytes(bild, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        var foto = _t.Haupt.Dienste.Fotos.Importiere(anlage.Id, "netzcode", bild);
        File.Delete(_t.Haupt.Dienste.Fotos.Pfad(foto));
    }

    [AvaloniaFact]
    public async Task Fehlende_Fotos_stehen_beim_Backup()
    {
        LegeMitFehlendemFoto();
        await Richte();

        // Auch nach einem Neustart.
        _t.StarteNeu();
        var m = Oeffne();
        var fenster = _t.Zeige();

        Assert.Equal("Backup ist unvollständig", m.Titel);
        Assert.Contains(fenster.Texte(), x => x.Contains("fehlt und ist nicht in der Sicherung"));
        Assert.Equal(("Backup unvollständig", false), (_t.Haupt.Sicherung.Text, _t.Haupt.Sicherung.Gesichert));
    }

    [AvaloniaFact]
    public async Task Passwort_aendern_erklaert_alte_Backups()
    {
        await Richte();
        var m = Oeffne();
        var fenster = _t.Zeige();
        fenster.Knopf("Passwort ändern").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains(fenster.Texte(), x => x.Contains("Frühere Backups behalten ihr altes Passwort."));

        m.Passwort = m.Wiederholung = "ein anderes Passwort";
        _uhr.Vor(TimeSpan.FromMinutes(1));
        m.PasswortSpeichernCommand.Execute(null);
        await Warte(() => !Backup.Laeuft);

        Assert.Equal("ein anderes Passwort", _tresor.Passwort);
        Assert.Equal(2, Dateien().Length);
    }

    // Kann Windows das Passwort nicht ablegen, sichert die App trotzdem und sagt es.
    [AvaloniaFact]
    public async Task Tresor_gescheitert()
    {
        _tresor.Defekt = true;
        var m = Oeffne();
        m.Passwort = m.Wiederholung = Passwort;
        await m.WaehleOrdnerCommand.ExecuteAsync(null);
        m.EinrichtenCommand.Execute(null);
        await Warte(() => !Backup.Laeuft);

        Assert.Single(Dateien());
        Assert.NotNull(m.Passworthinweis);

        // Ein älteres Passwort im Tresor darf danach nicht still weitergelten.
        _tresor.Passwort = "ein altes Passwort";
        _t.StarteNeu();
        Assert.False(Backup.IstEingerichtet);
    }

    [AvaloniaFact]
    public async Task Wiederherstellen_fragt_nach()
    {
        _t.Lege(name: "Alt eins");
        _t.Lege(name: "Alt zwei");
        await Richte();
        foreach (var a in _t.Speicher.Alle())
        {
            _t.Speicher.Loesche(a.Id);
        }

        _t.Lege(name: "Neu");
        var m = Oeffne();
        var fenster = _t.Zeige();
        await Warte(() => m.Dateien.Count == 1);

        m.Dateien[0].Wiederherstellen.Execute(null);
        await Warte(() => m.Bestaetigung is not null);
        Assert.Contains("Stand vom 15.06.2026, 12:00 wiederherstellen?", fenster.Texte());
        Assert.Contains(fenster.Texte(), x => x.Contains("2 Anlagen"));
        Assert.Equal("Neu", _t.Speicher.Alle().Single().Name);

        // Abbrechen ändert nichts.
        m.AbbrechenCommand.Execute(null);
        Assert.Null(m.Bestaetigung);
        Assert.Equal("Neu", _t.Speicher.Alle().Single().Name);

        m.Dateien[0].Wiederherstellen.Execute(null);
        await Warte(() => m.Bestaetigung is not null);
        var alt = _t.Haupt;
        m.BestaetigenCommand.Execute(null);
        await Warte(() => fenster.DataContext is HauptModell neu && neu != alt);
        _t.Uebernimm();

        Assert.Equal(["Alt eins", "Alt zwei"], _t.Speicher.Alle().Select(a => a.Name));
        Assert.IsType<StartModell>(_t.Haupt.Inhalt);
        Assert.Contains(fenster.Texte(), x => x.Contains("wiederhergestellt"));
    }

    [AvaloniaFact]
    public async Task Fremdes_Passwort_wird_erfragt()
    {
        _t.Lege(name: "Alt");
        await Richte();
        _tresor.Passwort = "inzwischen geändert";
        Backup.Lade();
        var m = Oeffne();
        await Warte(() => m.Dateien.Count == 1);

        m.Dateien[0].Wiederherstellen.Execute(null);
        await Warte(() => m.FragtPasswort);
        Assert.Null(m.Bestaetigung);
        m.Dateipasswort = "auch falsch";
        m.DateipasswortPruefenCommand.Execute(null);
        await Warte(() => m.Wiederherstellungsfehler is not null && !m.PrueftDatei);
        Assert.Null(m.Bestaetigung);

        m.Dateipasswort = Passwort;
        m.DateipasswortPruefenCommand.Execute(null);
        await Warte(() => m.Bestaetigung is not null);
        Assert.Contains("1 Anlage", m.Bestaetigung!.Text);
    }

    // Die Datei verschwindet zwischen Rückfrage und Tausch: Die bisherigen Daten sind wieder offen, mit Grund.
    [AvaloniaFact]
    public async Task Gescheitertes_Wiederherstellen_oeffnet_die_alten_Daten()
    {
        await Richte();
        _t.Lege(name: "Bleibt");
        var m = Oeffne();
        var fenster = _t.Zeige();
        _dialoge.Sicherung = Dateien()[0];
        await m.AndereDateiCommand.ExecuteAsync(null);
        await Warte(() => m.Bestaetigung is not null);
        File.Delete(Dateien()[0]);

        var alt = _t.Haupt;
        m.BestaetigenCommand.Execute(null);
        await Warte(() => fenster.DataContext is HauptModell neu && neu != alt);
        _t.Uebernimm();

        Assert.Equal("Bleibt", _t.Speicher.Alle().Single().Name);
        Assert.Contains("Beim Wiederherstellen gab es einen Fehler", _t.Haupt.Meldung);
        Assert.Contains("ist nicht da", _t.Haupt.Meldung);
    }

    [AvaloniaFact]
    public async Task Schliessen_wartet_nicht_lange()
    {
        await Richte();
        using var weiter = new ManualResetEventSlim();
        Backup.Erstelle = (_, _) =>
        {
            weiter.Wait(TimeSpan.FromSeconds(30));
            return new SicherungsErgebnis(false, null, 0, "Test");
        };
        var fenster = _t.Zeige();
        _ = Backup.Sichere();
        var zeit = System.Diagnostics.Stopwatch.StartNew();

        fenster.Close();

        Assert.False(fenster.IsVisible);
        Assert.InRange(zeit.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(8));
        weiter.Set();
    }
}
