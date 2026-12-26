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
        using var strom = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var kopie = new MemoryStream();
        strom.CopyTo(kopie);
        return kopie.ToArray();
    }

    // Abbild wie nach einem Stromausfall: Datenbank und WAL, solange die Verbindung offen ist.
    // Die -shm-Datei ist nur ein Index im Arbeitsspeicher und wird beim Öffnen neu aufgebaut.
    public string Stromausfall(string pfad)
    {
        var ziel = Datei("nach-ausfall.db");
        File.WriteAllBytes(ziel, Lies(pfad));
        File.WriteAllBytes(ziel + "-wal", Lies(pfad + "-wal"));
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
