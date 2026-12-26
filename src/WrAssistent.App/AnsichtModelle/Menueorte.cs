using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Wo eine Einstellung am Gerät steht.</summary>
public sealed record Menueort(string Menue, string Seite, string Feld);

internal static class Menueorte
{
    private const string Inbetriebnahme = "netzladung.strom.inbetriebnahme";

    /// <summary>Nach Sollwert, in der Reihenfolge der Einrichtung.</summary>
    public static Dictionary<string, Menueort> Lies(IReadOnlyList<Schritt> schritte)
    {
        var orte = new Dictionary<string, Menueort>();
        foreach (var schritt in schritte)
        {
            foreach (var feld in schritt.Felder)
            {
                var ort = new Menueort(schritt.Menue, schritt.Seite, feld.Name);
                orte.TryAdd(feld.SollwertId, ort);

                // Am Gerät ist es ein einziges Feld. Bei Niedervolt hat der Betriebsstrom keinen eigenen Schritt.
                if (feld.SollwertId == Inbetriebnahme)
                {
                    orte.TryAdd("netzladung.strom.betrieb", ort);
                }
            }
        }

        return orte;
    }
}
