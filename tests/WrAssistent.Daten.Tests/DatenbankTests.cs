using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten.Tests;

public sealed class DatenbankTests : IDisposable
{
    private readonly Testordner _ordner = new();

    public void Dispose() => _ordner.Dispose();

    [Fact]
    public void Neue_Datenbank_hat_Schema_WAL_Fremdschluessel_und_volle_Sicherheit()
    {
        var pfad = _ordner.Datei(Path.Combine("Unterordner mit Ümlaut;", "daten.db"));

        using var db = Datenbank.Oeffne(pfad);

        Assert.Equal(Datenbank.Migrationen.Count, db.SchemaVersion);
        Assert.Equal(pfad, db.Pfad);
        Assert.Equal("wal", Pragma(db, "journal_mode"));
        Assert.Equal(1L, Pragma(db, "foreign_keys"));
        Assert.Equal(2L, Pragma(db, "synchronous"));
    }

    [Fact]
    public void Schliessen_gibt_alle_Dateien_frei()
    {
        var pfad = _ordner.Datei();
        var db = Datenbank.Oeffne(pfad);
        new Einstellungen(db).Setze("k", "v");

        db.Dispose();

        Assert.False(File.Exists(pfad + "-wal"));
        Assert.False(File.Exists(pfad + "-shm"));
        using (new FileStream(pfad, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Assert.Throws<ObjectDisposedException>(() => new Einstellungen(db).Lies("k"));
        using var wieder = Datenbank.Oeffne(pfad);
        Assert.Equal("v", new Einstellungen(wieder).Lies("k"));
    }

    [Fact]
    public void Gescheiterte_Transaktion_hinterlaesst_nichts()
    {
        using var db = Datenbank.Oeffne(_ordner.Datei());

        Assert.Throws<InvalidOperationException>(() => db.Transaktion<int>(t =>
        {
            t.Fuehre("INSERT INTO einstellungen VALUES ('k', 'v')");
            throw new InvalidOperationException();
        }));

        Assert.Null(new Einstellungen(db).Lies("k"));
    }

    [Fact]
    public void Neuere_Datenbank_wird_nicht_geoeffnet()
    {
        var pfad = _ordner.Datei();
        Testordner.Sql(pfad, "CREATE TABLE zukunft(x); PRAGMA user_version = 99");
        var vorher = File.ReadAllBytes(pfad);

        Assert.Throws<DatenbankZuNeu>(() => Datenbank.Oeffne(pfad));

        Assert.Equal(vorher, File.ReadAllBytes(pfad));
        Assert.False(File.Exists(pfad + "-wal"));
    }

    [Fact]
    public void Neuere_sauber_geschlossene_WAL_Datei_bleibt_unveraendert()
    {
        var pfad = _ordner.Datei();
        Testordner.Sql(pfad, "PRAGMA journal_mode = WAL; CREATE TABLE zukunft(x); PRAGMA user_version = 99");
        Assert.False(File.Exists(pfad + "-wal"));
        var vorher = File.ReadAllBytes(pfad);

        Assert.Throws<DatenbankZuNeu>(() => Datenbank.Oeffne(pfad));

        Assert.Equal(vorher, File.ReadAllBytes(pfad));
    }

    [Theory]
    [InlineData(false, "-wal")]
    [InlineData(false, "-journal")]
    [InlineData(true, "-wal")]
    [InlineData(true, "-journal")]
    public void Reste_ohne_Datenbank_werden_nicht_angeruehrt(bool leereDatei, string endung)
    {
        var pfad = _ordner.Datei();
        if (leereDatei)
            File.WriteAllBytes(pfad, []);
        byte[] rest = [1, 2, 3, 4];
        File.WriteAllBytes(pfad + endung, rest);

        var fehler = Assert.Throws<DatenbankUnlesbar>(() => Datenbank.Oeffne(pfad));

        Assert.Contains(Path.GetFileName(pfad) + endung, fehler.Message);
        Assert.Equal(rest, File.ReadAllBytes(pfad + endung));
        Assert.Equal(leereDatei, File.Exists(pfad));
        if (leereDatei)
            Assert.Empty(File.ReadAllBytes(pfad));
    }

    [Fact]
    public void Abgelehntes_WAL_wird_gemeldet()
    {
        // Eine Datenbank im Arbeitsspeicher kann kein WAL, SQLite bleibt bei «memory».
        using var verbindung = new SqliteConnection("Data Source=:memory:");
        verbindung.Open();

        var fehler = Assert.Throws<DatenbankOhneWal>(() => Datenbank.SchalteWalEin(verbindung));

        Assert.Contains("WAL", fehler.Message);
    }

    [Fact]
    public void Neuere_Version_nur_im_WAL_wird_erkannt_und_nichts_veraendert()
    {
        var pfad = _ordner.Datei();
        using var db = Datenbank.Oeffne(pfad);
        db.Transaktion(t => t.Fuehre("PRAGMA user_version = 99"));
        var kopie = _ordner.Stromausfall(pfad);
        var datenbank = File.ReadAllBytes(kopie);
        var wal = File.ReadAllBytes(kopie + "-wal");

        Assert.Throws<DatenbankZuNeu>(() => Datenbank.Oeffne(kopie));

        Assert.Equal(datenbank, File.ReadAllBytes(kopie));
        Assert.Equal(wal, File.ReadAllBytes(kopie + "-wal"));
    }

    [Fact]
    public void Halb_geschriebene_Aenderung_wird_nach_einem_Absturz_zurueckgenommen()
    {
        var pfad = _ordner.Datei();
        var kopie = _ordner.Datei("nach-absturz.db");
        using (var verbindung = new SqliteConnection($"Data Source={pfad};Pooling=False"))
        {
            verbindung.Open();
            using var befehl = verbindung.CreateCommand();
            // Ohne WAL und mit winzigem Cache landet die offene Änderung schon in der Datei.
            befehl.CommandText = """
                PRAGMA cache_size = 1;
                CREATE TABLE alt(x TEXT);
                WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 200)
                INSERT INTO alt SELECT printf('%.500c', 'a') FROM n;
                BEGIN;
                UPDATE alt SET x = printf('%.500c', 'b');
                """;
            befehl.ExecuteNonQuery();
            File.WriteAllBytes(kopie, Testordner.Lies(pfad));
            File.WriteAllBytes(kopie + "-journal", Testordner.Lies(pfad + "-journal"));
        }

        using var db = Datenbank.Oeffne(kopie);

        Assert.Equal(Datenbank.Migrationen.Count, db.SchemaVersion);
        Assert.Equal(0L, Testordner.Sql(kopie, "SELECT count(*) FROM alt WHERE x LIKE 'b%'"));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("Das ist keine Datenbank, sondern ein laengerer Text mit mehr als hundert Zeichen. Nochmals: keine Datenbank, nur Text.")]
    [InlineData("SQLite format 3\0 und danach nur Unsinn, der keine Datenbank ergibt. Und noch mehr Unsinn, bis der Kopf voll ist. Ende.")]
    public void Fremde_Datei_wird_abgelehnt_und_bleibt_unveraendert(string inhalt)
    {
        var pfad = _ordner.Datei();
        File.WriteAllText(pfad, inhalt);
        var vorher = File.ReadAllBytes(pfad);

        var fehler = Assert.Throws<DatenbankUnlesbar>(() => Datenbank.Oeffne(pfad));

        Assert.Contains("keine lesbare Datenbank", fehler.Message);
        Assert.Equal(vorher, File.ReadAllBytes(pfad));
    }

    [Fact]
    public void Gescheiterte_Migration_laesst_Version_und_Daten_stehen()
    {
        var pfad = _ordner.Datei();
        using (var db = Datenbank.Oeffne(pfad))
            new Einstellungen(db).Setze("k", "v");
        var version = Datenbank.Migrationen.Count;
        string[] migrationen = [.. Datenbank.Migrationen, "DELETE FROM einstellungen; CREATE TABLE neu(x); KAPUTT;"];

        Assert.Throws<UmstellungFehler>(() => Datenbank.Oeffne(pfad, migrationen));

        using var wieder = Datenbank.Oeffne(pfad);
        Assert.Equal(version, wieder.SchemaVersion);
        Assert.Equal("v", new Einstellungen(wieder).Lies("k"));
        Assert.Equal(0L, Testordner.Sql(pfad, "SELECT count(*) FROM sqlite_master WHERE name = 'neu'"));
    }

    [Fact]
    public void Neue_Migration_wird_nachgezogen_und_behaelt_die_Daten()
    {
        var pfad = _ordner.Datei();
        using (var db = Datenbank.Oeffne(pfad))
            new Einstellungen(db).Setze("k", "v");
        string[] migrationen = [.. Datenbank.Migrationen, "CREATE TABLE neu(x);"];

        using var neu = Datenbank.Oeffne(pfad, migrationen);

        Assert.Equal(migrationen.Length, neu.SchemaVersion);
        Assert.Equal("v", new Einstellungen(neu).Lies("k"));
    }

    [Fact]
    public void Abgebrochene_Erstanlage_hinterlaesst_keine_Datenbank()
    {
        var pfad = _ordner.Datei();

        Assert.Throws<SqliteException>(() =>
            Datenbank.Oeffne(pfad, [.. Datenbank.Migrationen, "KAPUTT;"]));

        Assert.False(File.Exists(pfad));
        Assert.False(File.Exists(pfad + "-wal"));
        Assert.False(File.Exists(pfad + "-journal"));
        using var db = Datenbank.Oeffne(pfad);
        Assert.Equal(Datenbank.Migrationen.Count, db.SchemaVersion);
    }

    // Ein nicht geschlossener Befehl hält die Datei offen, wenn die Speicherbereinigung ihn vor der Verbindung
    // erwischt. Das trifft nur manchmal, daher viele Runden und eine Bereinigung nach der anderen.
    [Fact]
    public void Dateien_sind_nach_dem_Schliessen_frei_auch_waehrend_der_Speicherbereinigung()
    {
        using var ende = new CancellationTokenSource();
        var bereinigung = new Thread(() =>
        {
            while (!ende.IsCancellationRequested)
            {
                GC.Collect(0);
                Thread.Sleep(1); // sonst kommt der Test selbst nicht mehr zum Zug
            }
        });
        bereinigung.Start();
        try
        {
            var dauer = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 300 && dauer.Elapsed < TimeSpan.FromSeconds(8); i++)
            {
                var pfad = _ordner.Datei($"{i}.db");
                using (var db = Datenbank.Oeffne(pfad))
                {
                    var einstellungen = new Einstellungen(db);
                    einstellungen.Setze("k", "v");
                    Assert.Equal("v", einstellungen.Lies("k"));
                    Assert.Empty(new AnlagenSpeicher(db).Alle());
                }
                Assert.False(File.Exists(pfad + "-wal"), $"Runde {i}");
            }
        }
        finally
        {
            ende.Cancel();
            bereinigung.Join();
        }
    }

    // So sieht es aus, wenn beim allerersten Start der Strom ausfällt.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reste_einer_Erstanlage_werden_verworfen(bool leereDatei)
    {
        var pfad = _ordner.Datei();
        if (leereDatei)
            File.WriteAllBytes(pfad, []);
        foreach (var endung in new[] { ".neu", ".neu-wal", ".neu-shm", ".neu-journal" })
            File.WriteAllBytes(pfad + endung, [1, 2, 3, 4]);

        using var db = Datenbank.Oeffne(pfad);

        Assert.Equal(Datenbank.Migrationen.Count, db.SchemaVersion);
        Assert.Equal("wal", Pragma(db, "journal_mode"));
        Assert.False(File.Exists(pfad + ".neu"));
        Assert.False(File.Exists(pfad + ".neu-wal"));
        Assert.False(File.Exists(pfad + ".neu-journal"));
    }

    [Fact]
    public void Reste_einer_Erstanlage_neben_einer_Datenbank_schaden_ihr_nicht()
    {
        var pfad = _ordner.Datei();
        using (var db = Datenbank.Oeffne(pfad))
            new Einstellungen(db).Setze("k", "v");
        foreach (var endung in new[] { ".neu", ".neu-wal" })
            File.WriteAllBytes(pfad + endung, [1, 2, 3, 4]);

        using var wieder = Datenbank.Oeffne(pfad);

        Assert.Equal("v", new Einstellungen(wieder).Lies("k"));
    }

    [Fact]
    public void Datenbank_vom_ersten_Stand_wird_angehoben_und_behaelt_ihre_Anlage()
    {
        var pfad = _ordner.Datei();
        var id = Guid.NewGuid();
        Datenbank.Oeffne(pfad, [Datenbank.Migrationen[0]]).Dispose();
        Testordner.Sql(pfad, $"""
            INSERT INTO anlagen VALUES ('{id}', 'Haus Süd', 'Musterdorf', 'Bestand', 'm', 'b', 3, 9000, '0.92', 1, 0,
                'Typ', 'SN-0', '1.0', '2026-01-02T03:04:05.0000000+01:00', 'Bemerkung');
            INSERT INTO schritte VALUES ('{id}', 'batterie', 'Erledigt');
            INSERT INTO istwerte VALUES ('{id}', 'spannung', '43.6', '2026-01-02T03:04:05.0000000+01:00', 'Abgetippt');
            """);

        using var db = Datenbank.Oeffne(pfad);

        Assert.Equal(Datenbank.Migrationen.Count, db.SchemaVersion);
        var speicher = new AnlagenSpeicher(db);
        Assert.Equal(new Anlage(id, "Haus Süd", "Musterdorf", Anlagenart.Bestand,
                new WrAssistent.Kern.Eckdaten("m", "b", 3, 9000, 0.92m, true, false), "Typ", "SN-0", "1.0",
                new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1))),
            Assert.Single(speicher.Alle()));
        Assert.Equal("Bemerkung", speicher.Bemerkung(id));
        Assert.Equal(Schrittstand.Erledigt, speicher.Schritte(id)["batterie"]);
        Assert.Equal("43.6", Assert.Single(speicher.Istwerte(id)).Wert);
    }

    private static object? Pragma(Datenbank db, string name) =>
        db.Transaktion(t => t.Wert($"PRAGMA {name}"));
}
