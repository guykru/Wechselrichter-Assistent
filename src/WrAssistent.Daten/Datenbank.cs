using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Die Datei stammt von einer neueren Version der App. Sie wurde nicht verändert.</summary>
public class DatenbankZuNeu(string meldung) : Exception(meldung);

/// <summary>Die Datei ist keine SQLite-Datenbank oder beschädigt.</summary>
public class DatenbankUnlesbar(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>SQLite hat den WAL-Modus abgelehnt, etwa auf einem Laufwerk, das ihn nicht unterstützt.</summary>
public class DatenbankOhneWal(string meldung) : Exception(meldung);

public sealed class Datenbank : IDisposable
{
    private const int SqliteNurLesen = 8;
    private const int SqliteBeschaedigt = 11;
    private const int SqliteKeineDatenbank = 26;

    private readonly string _verbindungstext;
    private bool _geschlossen;

    private Datenbank(string pfad)
    {
        Pfad = pfad;
        _verbindungstext = Verbindungstext(pfad, SqliteOpenMode.ReadWriteCreate, pool: true);
    }

    internal string Pfad { get; }

    public int SchemaVersion => Transaktion(LiesVersion);

    /// <summary>Die eingebetteten Skripte; das n-te hebt das Schema auf Version n.</summary>
    internal static IReadOnlyList<string> Migrationen { get; } = LiesMigrationen();

    public static Datenbank Oeffne(string pfad) => Oeffne(pfad, Migrationen);

    internal static Datenbank Oeffne(string pfad, IReadOnlyList<string> migrationen)
    {
        pfad = Path.GetFullPath(pfad);
        // Sonst entstünde hier eine leere Datenbank, während die richtige noch im Arbeitsordner liegt.
        if (Datentausch.IstUnterbrochen(Path.GetDirectoryName(pfad)!))
            throw new WiederherstellungFehler("Eine Wiederherstellung wurde unterbrochen und ist noch nicht " +
                "abgeschlossen. Bitte die App neu starten. Es wurde nichts verändert.");
        Directory.CreateDirectory(Path.GetDirectoryName(pfad)!);
        var db = new Datenbank(pfad);
        try
        {
            // Zuerst nur lesen: Eine fremde oder neuere Datei darf nicht verändert werden.
            var datei = new FileInfo(pfad);
            if (!datei.Exists || datei.Length == 0)
            {
                PruefeAufReste(pfad);
                LegeAn(pfad, migrationen);
            }
            else
            {
                PruefeVorhandeneDatei(pfad, migrationen.Count);
            }
            db.Migriere(migrationen);
            return db;
        }
        catch (SqliteException e) when (e.SqliteErrorCode is SqliteBeschaedigt or SqliteKeineDatenbank)
        {
            db.Dispose();
            throw Unlesbar(pfad, e);
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    /// <summary>Führt die Arbeit als Ganzes aus: Bei einer Ausnahme bleibt nichts davon stehen.</summary>
    internal T Transaktion<T>(Func<SqliteTransaction, T> arbeit)
    {
        using var verbindung = Verbinde();
        using var transaktion = verbindung.BeginTransaction();
        var ergebnis = arbeit(transaktion);
        transaktion.Commit();
        return ergebnis;
    }

    /// <summary>
    /// Kopiert die Datenbank mit der Backup-Funktion von SQLite in eine einzelne Datei ohne WAL.
    /// Liefert die Anzahl Anlagen im selben Stand der Quelle.
    /// </summary>
    internal int Schnappschuss(string ziel)
    {
        using var quelle = Verbinde();
        // Nur lesend: Zählung und Kopie sehen denselben Stand, andere dürfen weiter schreiben.
        using var lesen = quelle.BeginTransaction(deferred: true);
        var anlagen = Convert.ToInt32(lesen.Befehl("SELECT count(*) FROM anlagen").ExecuteScalar());
        using var kopie = new SqliteConnection(Verbindungstext(ziel, SqliteOpenMode.ReadWriteCreate, pool: false));
        kopie.Open();
        quelle.BackupDatabase(kopie);
        Ausfuehren(kopie, "PRAGMA journal_mode = DELETE");
        return anlagen;
    }

    /// <summary>Gibt alle Dateien frei, damit sie unter Windows ersetzt werden können.</summary>
    public void Dispose()
    {
        if (_geschlossen)
            return;
        _geschlossen = true;
        using var verbindung = new SqliteConnection(_verbindungstext);
        SqliteConnection.ClearPool(verbindung);
    }

    private SqliteConnection Verbinde()
    {
        ObjectDisposedException.ThrowIf(_geschlossen, this);
        var verbindung = new SqliteConnection(_verbindungstext);
        try
        {
            verbindung.Open();
            // FULL: Ein bestätigter Schritt übersteht auch einen Stromausfall.
            Ausfuehren(verbindung, "PRAGMA synchronous = FULL");
            return verbindung;
        }
        catch
        {
            verbindung.Dispose();
            throw;
        }
    }

    private void Migriere(IReadOnlyList<string> migrationen)
    {
        using (var verbindung = Verbinde())
            SchalteWalEin(verbindung);

        bool offen;
        do
        {
            offen = Transaktion(t =>
            {
                // Die Version wird in der Transaktion gelesen, falls die App zweimal startet.
                var version = LiesVersion(t);
                PruefeVersion(version, migrationen.Count);
                if (version == migrationen.Count)
                    return false;
                t.Befehl(migrationen[version]).ExecuteNonQuery();
                t.Befehl($"PRAGMA user_version = {version + 1}").ExecuteNonQuery();
                return true;
            });
        }
        while (offen);
    }

    internal static void SchalteWalEin(SqliteConnection verbindung)
    {
        // Lehnt SQLite ab, kommt keine Ausnahme, sondern der bisherige Modus zurück.
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = "PRAGMA journal_mode = WAL";
        var modus = befehl.ExecuteScalar() as string;
        if (!string.Equals(modus, "wal", StringComparison.OrdinalIgnoreCase))
            throw new DatenbankOhneWal(
                $"Die Datenbank lässt sich nicht in den WAL-Modus schalten (Modus «{modus}»). " +
                "Sie muss auf einem lokalen Laufwerk liegen.");
    }

    // Entsteht unter anderem Namen und wird erst fertig umbenannt: Fällt beim allerersten Start der Strom
    // aus, liegt unter «pfad» nichts Halbes, das den nächsten Start blockiert.
    private static void LegeAn(string pfad, IReadOnlyList<string> migrationen)
    {
        var neu = pfad + ".neu";
        foreach (var endung in new[] { "", "-wal", "-shm", "-journal" })
            File.Delete(neu + endung);

        using (var db = new Datenbank(neu))
            db.Migriere(migrationen);

        // Erst ohne WAL steht alles in der Datei selbst.
        if (File.Exists(neu + "-wal"))
            throw new IOException($"Die neue Datenbank «{neu}» liess sich nicht sauber schliessen.");

        // Überschrieben wird höchstens die leere Datei, die vorher schon da war.
        File.Move(neu, pfad, overwrite: File.Exists(pfad) && new FileInfo(pfad).Length == 0);
    }

    private static void PruefeVorhandeneDatei(string pfad, int bekannt)
    {
        // SQLite hält sehr kurze Dateien für leer und würde sie überschreiben.
        Span<byte> kopf = stackalloc byte[16];
        using (var strom = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (strom.ReadAtLeast(kopf, kopf.Length, throwOnEndOfStream: false) < kopf.Length
                || !kopf.SequenceEqual("SQLite format 3\0"u8))
                throw Unlesbar(pfad);
        }

        try
        {
            PruefeVersion(LiesVersion(pfad, SqliteOpenMode.ReadOnly), bekannt);
        }
        catch (SqliteException e) when (e.SqliteErrorCode == SqliteNurLesen)
        {
            // Nach einem Absturz muss SQLite erst aufräumen, und das braucht Schreibrecht.
            PruefeVersion(LiesVersion(pfad, SqliteOpenMode.ReadWrite), bekannt);
        }
    }

    // Ohne Datenbank daneben würde SQLite WAL oder Journal verwerfen, und darin können Daten stecken.
    private static void PruefeAufReste(string pfad)
    {
        foreach (var rest in new[] { pfad + "-wal", pfad + "-journal" })
        {
            if (File.Exists(rest))
                throw new DatenbankUnlesbar(
                    $"Die Datenbank «{pfad}» fehlt oder ist leer, aber «{Path.GetFileName(rest)}» liegt noch daneben. " +
                    "Darin können Daten stecken. Es wurde nichts verändert.");
        }
    }

    private static int LiesVersion(string pfad, SqliteOpenMode modus)
    {
        using var verbindung = new SqliteConnection(Verbindungstext(pfad, modus, pool: false));
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(befehl.ExecuteScalar());
    }

    private static int LiesVersion(SqliteTransaction t) =>
        Convert.ToInt32(t.Befehl("PRAGMA user_version").ExecuteScalar());

    private static void PruefeVersion(int version, int bekannt)
    {
        if (version > bekannt)
            throw new DatenbankZuNeu(
                $"Die Datenbank hat den Stand {version}, diese App kennt nur den Stand {bekannt}. " +
                "Bitte die neuere Version der App verwenden. Die Datei wurde nicht verändert.");
    }

    private static DatenbankUnlesbar Unlesbar(string pfad, Exception? ursache = null) =>
        new($"Die Datei «{pfad}» ist keine lesbare Datenbank. Sie ist beschädigt oder gehört nicht zu dieser App.",
            ursache);

    private static string Verbindungstext(string pfad, SqliteOpenMode modus, bool pool) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = pfad,
            Mode = modus,
            Pooling = pool,
            ForeignKeys = true,
        }.ToString();

    private static void Ausfuehren(SqliteConnection verbindung, string sql)
    {
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = sql;
        befehl.ExecuteNonQuery();
    }

    private static List<string> LiesMigrationen()
    {
        var assembly = typeof(Datenbank).Assembly;
        // Die Namen beginnen mit der dreistelligen Nummer, die Sortierung ist die Reihenfolge.
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Migrationen/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select((name, i) =>
            {
                if (!name.StartsWith($"Migrationen/{i + 1:000}_", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Die Migration Nummer {i + 1} fehlt: {name}");
                using var leser = new StreamReader(assembly.GetManifestResourceStream(name)!);
                return leser.ReadToEnd();
            })
            .ToList();
    }
}

internal static class SqlErweiterungen
{
    /// <summary>Ein Befehl innerhalb der Transaktion; Werte gehen immer als Parameter hinein.</summary>
    public static SqliteCommand Befehl(this SqliteTransaction t, string sql, params (string Name, object? Wert)[] werte)
    {
        var befehl = t.Connection!.CreateCommand();
        befehl.Transaction = t;
        befehl.CommandText = sql;
        foreach (var (name, wert) in werte)
            befehl.Parameters.AddWithValue(name, wert ?? DBNull.Value);
        return befehl;
    }
}
