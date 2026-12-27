using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten.Tests;

// Ein eigener Ordner je Test. Die Tests schliessen ihre Datenbanken selbst: ClearAllPools würde
// auch die Verbindungen parallel laufender Tests schliessen.
public sealed class Testordner : IDisposable
{
    private readonly string _ordner = Directory.CreateTempSubdirectory("wr-daten-").FullName;

    public string Datei(string name = "daten.db") => Path.Combine(_ordner, name);

    public void Dispose()
    {
        Directory.Delete(_ordner, recursive: true);
    }

    // Liest auch Dateien, die SQLite gerade offen hält.
    public static byte[] Lies(string pfad)
    {
        // Auf dem Mac stossen sich die Sperren von .NET und SQLite. Ein Klon der Datei kommt ohne Sperre aus.
        if (OperatingSystem.IsMacOS())
        {
            var klon = $"{pfad}.{Guid.NewGuid():N}";
            File.Copy(pfad, klon);
            return File.ReadAllBytes(klon);
        }

        using var strom = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var kopie = new MemoryStream();
        strom.CopyTo(kopie);
        return kopie.ToArray();
    }

    // Abbild wie nach einem Absturz ohne sauberes Schliessen: Datenbank, WAL und dessen Index (-shm),
    // kopiert, solange die Verbindung noch offen ist.
    public string Stromausfall(string pfad)
    {
        var ziel = Datei("nach-ausfall.db");
        File.WriteAllBytes(ziel, Lies(pfad));
        File.WriteAllBytes(ziel + "-wal", Lies(pfad + "-wal"));
        File.WriteAllBytes(ziel + "-shm", Lies(pfad + "-shm"));
        return ziel;
    }

    // Verbindung an der App vorbei, ohne Pool.
    public static object? Sql(string pfad, string sql)
    {
        using var verbindung = new SqliteConnection($"Data Source={pfad};Pooling=False");
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = sql;
        return befehl.ExecuteScalar();
    }
}
