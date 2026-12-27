namespace WrAssistent.App.Demo;

public enum Demoschritt { Einschalten, Beenden, Zuruecksetzen }

/// <summary>
/// Verwaltet den Ordner mit den erfundenen Daten. Er liegt neben den echten, die Dateien der echten Daten fasst
/// diese Klasse nie an. Gibt es den fertigen Ordner, ist der Demo-Modus eingeschaltet. Siehe docs/plan-demo.md.
/// </summary>
public sealed class Demomodus(string datenordner)
{
    private const string Name = "demo";
    private const string WegName = "demo-weg-";

    private string Ordner => Path.Combine(datenordner, Name);

    private string Neu => Path.Combine(datenordner, "demo-neu");

    /// <summary>Die Datenbank der Demo.</summary>
    public string Pfad => Path.Combine(Ordner, "daten.db");

    public bool IstAktiv => File.Exists(Pfad);

    /// <summary>
    /// Legt die Demo an oder ersetzt eine bisherige. Die neue ist fertig, bevor sie gilt: Scheitert etwas, bleibt
    /// alles, wie es war.
    /// </summary>
    /// <param name="lege">Legt die Datenbank unter diesem Pfad an und schliesst sie wieder.</param>
    public void Baue(Action<string> lege)
    {
        Raeume();
        Directory.CreateDirectory(Neu);
        try
        {
            lege(Path.Combine(Neu, Path.GetFileName(Pfad)));
            LegeWeg();
            Directory.Move(Neu, Ordner);
        }
        finally
        {
            Raeume();
        }
    }

    /// <summary>Beendet den Demo-Modus und löscht seine Daten. Ab dem Umbenennen gelten wieder die echten.</summary>
    public void Beende()
    {
        LegeWeg();
        Raeume();
    }

    private void LegeWeg()
    {
        if (Directory.Exists(Ordner))
        {
            Directory.Move(Ordner, Path.Combine(datenordner, WegName + Guid.NewGuid().ToString("N")));
        }
    }

    public void VersucheZuBeenden()
    {
        try
        {
            Beende();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Der nächste Start versucht es wieder.
        }
    }

    /// <summary>Löscht, was ein abgebrochener Bau oder ein früheres Ende stehen liess. Was klemmt, bleibt fürs nächste Mal.</summary>
    public void Raeume()
    {
        if (!Directory.Exists(datenordner))
        {
            return;
        }

        foreach (var rest in Directory.GetDirectories(datenordner, WegName + "*").Append(Neu).Where(Directory.Exists))
        {
            try
            {
                Directory.Delete(rest, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Zum Beispiel ist noch ein Bild in einem anderen Programm offen.
            }
        }
    }
}
