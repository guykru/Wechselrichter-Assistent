namespace WrAssistent.Daten;

/// <summary>Einzelne Werte der App, etwa Zielordner und Zeit der letzten erfolgreichen Sicherung.</summary>
public class Einstellungen(Datenbank db)
{
    public string? Lies(string schluessel) => db.Transaktion(t =>
        t.Wert("SELECT wert FROM einstellungen WHERE schluessel = $schluessel", ("$schluessel", schluessel))
            as string);

    /// <summary>Alle Einstellungen, nach Schlüssel sortiert.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Alle() => db.Transaktion(t =>
        t.Lies(z => KeyValuePair.Create(z.GetString(0), z.GetString(1)),
            "SELECT schluessel, wert FROM einstellungen ORDER BY schluessel"));

    public void Setze(string schluessel, string wert) => db.Transaktion(t =>
        t.Fuehre(
            "INSERT INTO einstellungen (schluessel, wert) VALUES ($schluessel, $wert) " +
            "ON CONFLICT (schluessel) DO UPDATE SET wert = excluded.wert",
            ("$schluessel", schluessel), ("$wert", wert)));
}
