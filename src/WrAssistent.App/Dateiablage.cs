namespace WrAssistent.App;

/// <summary>Schreibt Dateien, die der Installateur weitergibt.</summary>
public static class Dateiablage
{
    /// <summary>
    /// Schreibt zuerst eine Hilfsdatei daneben und ersetzt das Ziel erst, wenn sie vollständig ist.
    /// Scheitert etwas, bleibt eine vorhandene Datei, wie sie war.
    /// </summary>
    public static void Schreibe(string pfad, Action<Stream> inhalt)
    {
        var vorlaeufig = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(pfad))!, $"wra-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var strom = new FileStream(vorlaeufig, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                inhalt(strom);
                strom.Flush(flushToDisk: true);
            }

            File.Move(vorlaeufig, pfad, overwrite: true);
        }
        finally
        {
            try
            {
                File.Delete(vorlaeufig);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Der eigentliche Fehler ist wichtiger als ein Rest.
            }
        }
    }
}
