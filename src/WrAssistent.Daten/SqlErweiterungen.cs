using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>
/// Der einzige Ort, an dem SQL-Befehle entstehen. Er gibt nie einen Befehl oder Leser heraus, sondern schliesst
/// beide selbst: Räumt die Speicherbereinigung einen vergessenen Befehl zu spät weg, bleibt die Datei auch nach
/// dem Schliessen der Verbindung offen und lässt sich nicht umbenennen. Werte gehen immer als Parameter hinein.
/// </summary>
internal static class SqlErweiterungen
{
    /// <summary>Führt die Anweisungen aus und liefert die Anzahl geänderter Zeilen.</summary>
    public static int Fuehre(this SqliteTransaction t, string sql, params (string, object?)[] werte) =>
        Mit(t.Connection!, t, sql, werte, b => b.ExecuteNonQuery());

    /// <summary>Der erste Wert der ersten Zeile, null ohne Zeile.</summary>
    public static object? Wert(this SqliteTransaction t, string sql, params (string, object?)[] werte) =>
        Mit(t.Connection!, t, sql, werte, b => b.ExecuteScalar());

    public static List<T> Lies<T>(this SqliteTransaction t, Func<SqliteDataReader, T> zeile, string sql,
        params (string, object?)[] werte) => Mit(t.Connection!, t, sql, werte, b => Zeilen(b, zeile));

    public static int Fuehre(this SqliteConnection v, string sql, params (string, object?)[] werte) =>
        Mit(v, null, sql, werte, b => b.ExecuteNonQuery());

    public static object? Wert(this SqliteConnection v, string sql, params (string, object?)[] werte) =>
        Mit(v, null, sql, werte, b => b.ExecuteScalar());

    public static List<T> Lies<T>(this SqliteConnection v, Func<SqliteDataReader, T> zeile, string sql,
        params (string, object?)[] werte) => Mit(v, null, sql, werte, b => Zeilen(b, zeile));

    private static T Mit<T>(SqliteConnection verbindung, SqliteTransaction? transaktion, string sql,
        (string Name, object? Wert)[] werte, Func<SqliteCommand, T> arbeit)
    {
        using var befehl = verbindung.CreateCommand();
        befehl.Transaction = transaktion;
        befehl.CommandText = sql;
        foreach (var (name, wert) in werte)
            befehl.Parameters.AddWithValue(name, wert ?? DBNull.Value);
        return arbeit(befehl);
    }

    private static List<T> Zeilen<T>(SqliteCommand befehl, Func<SqliteDataReader, T> zeile)
    {
        using var leser = befehl.ExecuteReader();
        var liste = new List<T>();
        while (leser.Read())
            liste.Add(zeile(leser));
        return liste;
    }
}
