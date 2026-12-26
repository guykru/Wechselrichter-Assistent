namespace WrAssistent.Daten;

/// <summary>Einzelne Werte der App, etwa Zielordner und Zeit der letzten erfolgreichen Sicherung.</summary>
public class Einstellungen(Datenbank db)
{
    public string? Lies(string schluessel) => db.Transaktion(t =>
        t.Befehl("SELECT wert FROM einstellungen WHERE schluessel = $schluessel", ("$schluessel", schluessel))
            .ExecuteScalar() as string);

    public void Setze(string schluessel, string wert) => db.Transaktion(t =>
        t.Befehl(
                "INSERT INTO einstellungen (schluessel, wert) VALUES ($schluessel, $wert) " +
                "ON CONFLICT (schluessel) DO UPDATE SET wert = excluded.wert",
                ("$schluessel", schluessel), ("$wert", wert))
            .ExecuteNonQuery());
}
