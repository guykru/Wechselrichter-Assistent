using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App;

/// <summary>
/// Legt ein PDF aus dem Verlauf zum Ansehen in den Datenordner. Dort gilt derselbe Schutz wie für die Datenbank.
/// Beim Starten und Schliessen räumt die App den Ordner leer.
/// </summary>
public sealed class Pdfansicht(Dienste dienste)
{
    private string Ordner => Path.Combine(dienste.Datenordner, "pdf-ansicht");

    /// <summary>Null, wenn es geklappt hat, sonst was schiefging.</summary>
    public async Task<string?> Oeffne(Verlaufseintrag eintrag, IDateidialoge dialoge)
    {
        try
        {
            // Je Eintrag ein Ordner: So behält die Datei ihren Namen, und eine offene muss niemand überschreiben.
            var ordner = Directory.CreateDirectory(Path.Combine(Ordner, eintrag.Id.ToString("N"))).FullName;
            var pfad = Path.Combine(ordner, Path.GetFileName(eintrag.Dateiname));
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

    /// <summary>Was noch in einem anderen Programm offen ist, bleibt bis zum nächsten Mal.</summary>
    public void Raeume()
    {
        try
        {
            if (Directory.Exists(Ordner))
            {
                foreach (var ordner in Directory.GetDirectories(Ordner))
                {
                    Directory.Delete(ordner, recursive: true);
                }

                Directory.Delete(Ordner);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
