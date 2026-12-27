using WrAssistent.App.AnsichtModelle;
using WrAssistent.Protokoll;

namespace WrAssistent.App;

/// <summary>Bestimmt, wohin ein PDF kommt: in den festen Ordner oder dorthin, wo es der Installateur haben will.</summary>
public static class Pdfziel
{
    /// <summary>Der Parameter des Befehls «An einem anderen Ort speichern».</summary>
    public const string Woanders = "woanders";

    /// <returns>Null heisst abgebrochen.</returns>
    public static Task<string?> Bestimme(HauptModell haupt, string titel, ProtokollDaten daten, bool woanders) =>
        Bestimme(haupt, titel, ProtokollErsteller.Dateiname(daten), woanders);

    /// <param name="name">Der Dateiname, den das PDF bekommen soll.</param>
    /// <returns>Null heisst abgebrochen.</returns>
    public static async Task<string?> Bestimme(HauptModell haupt, string titel, string name, bool woanders)
    {
        if (!woanders && haupt.PdfOrdner is { } ordner)
        {
            // Ein Netzlaufwerk, das fehlt, antwortet erst nach Sekunden.
            if (await Task.Run(() => Freier(ordner, name)) is { } pfad)
            {
                return pfad;
            }

            titel = $"Der feste Ordner ist nicht erreichbar. {titel}";
        }

        return haupt.Dialoge is { } dialoge ? await dialoge.SpeicherePdf(titel, name) : null;
    }

    // Zwei Anlagen können gleich heissen. Ohne Rückfrage wird darum nie etwas ersetzt.
    private static string? Freier(string ordner, string name)
    {
        if (!Directory.Exists(ordner))
        {
            return null;
        }

        var (stamm, endung) = (Path.GetFileNameWithoutExtension(name), Path.GetExtension(name));
        var pfad = Path.Combine(ordner, name);
        for (var i = 2; Path.Exists(pfad); i++)
        {
            pfad = Path.Combine(ordner, $"{stamm}_{i}{endung}");
        }

        return pfad;
    }
}
