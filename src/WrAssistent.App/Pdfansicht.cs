using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App;

/// <summary>
/// Legt ein PDF aus dem Verlauf zum Ansehen in den Datenordner. Dort gilt derselbe Schutz wie für die Datenbank.
/// Beim Starten und Schliessen räumt die App den Ordner leer.
/// </summary>
public sealed class Pdfansicht(Dienste dienste)
{
    public const string NochOffen =
        "Ein geöffnetes PDF liess sich nicht löschen. Schliesse es, die App löscht es beim nächsten Start.";

    private string Ordner => Path.Combine(dienste.Datenordner, "pdf-ansicht");

    /// <summary>Null, wenn es geklappt hat, sonst was schiefging.</summary>
    public async Task<string?> Oeffne(Verlaufseintrag eintrag, IDateidialoge dialoge)
    {
        try
        {
            // Je Eintrag ein Ordner: So behält die Datei ihren Namen, und eine offene muss niemand überschreiben.
            var ordner = Directory.CreateDirectory(Path.Combine(Ordner, eintrag.Id.ToString("N"))).FullName;
            var pfad = Path.Combine(ordner, Name(eintrag.Dateiname));
            if (!File.Exists(pfad))
            {
                if (dienste.Verlauf.Pdf(eintrag.Id) is not { } pdf)
                {
                    return "Dieses Protokoll gibt es nicht mehr.";
                }

                await Task.Run(() => Dateiablage.Schreibe(pfad, strom => strom.Write(pdf)));
            }

            return await dialoge.Oeffne(pfad) ? null : "Für PDF ist auf diesem Laptop kein Programm eingerichtet.";
        }
        // Was ein fremdes Programm beim Start tut, soll die App nicht beenden.
        catch (Exception e)
        {
            return $"Das PDF lässt sich nicht öffnen: {e.Message}";
        }
    }

    /// <summary>Was noch in einem anderen Programm offen ist, bleibt bis zum nächsten Mal. Dann ist es falsch.</summary>
    public bool Raeume()
    {
        try
        {
            if (!Directory.Exists(Ordner))
            {
                return true;
            }

            var leer = true;
            foreach (var ordner in Directory.GetDirectories(Ordner))
            {
                leer &= Loesche(ordner);
            }

            return leer && Loesche(Ordner);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Einzeln: Ein offenes PDF darf die anderen nicht aufhalten.
    private static bool Loesche(string ordner)
    {
        try
        {
            Directory.Delete(ordner, recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Der Name kann aus einem fremden Backup stammen. Windows entscheidet nach der Endung, was es startet.
    internal static string Name(string dateiname)
    {
        var name = string.Concat(dateiname.Select(z => char.IsLetterOrDigit(z) || z is '-' or '_' or '.' or ' ' ? z : '_'));
        return name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name : name + ".pdf";
    }
}
