using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Ob Leistung, Batteriemodul und Anzahl Module gewählt sind. Neue Anlagen beginnen ohne Vorauswahl, in
/// der Datenbank als leere Id und 0 Module. Bis dahin rechnet niemand: Wer Sollwerte oder Schritte
/// braucht, fragt darum hier und nicht direkt das Herstellermodul.
/// </summary>
public static class Auswahl
{
    public static readonly Eckdaten Leer = new("", "", 0, 0, null, false, false);

    /// <summary>Was noch zu wählen ist, in der Reihenfolge der Eingaben. Leer beim unbekannten Modell.</summary>
    public static IReadOnlyList<string> Fehlt(IHerstellerModul modul, Eckdaten e)
    {
        var modellBekannt = modul.Modelle.Any(m => m.Id == e.ModellId);
        if (!modellBekannt && e.ModellId.Length > 0)
        {
            return [];
        }

        var fehlt = new List<string>();
        if (!modellBekannt)
        {
            fehlt.Add("Leistung laut Typenschild");
        }

        if (e.BatterieId.Length == 0)
        {
            fehlt.Add("Batteriemodul");
        }

        if (e.Module < 1)
        {
            fehlt.Add("Anzahl Module");
        }

        return fehlt;
    }

    public static Sollwertsatz Berechne(IHerstellerModul modul, Eckdaten e) =>
        IstGetroffen(e) ? modul.Berechne(e) : new Sollwertsatz(modul.Regelversion, [], []);

    public static IReadOnlyList<Schritt> Schritte(IHerstellerModul modul, Eckdaten e) =>
        IstGetroffen(e) ? modul.Schritte(e) : [];

    /// <summary>Null, solange etwas fehlt. Ein leeres Ergebnis sähe aus wie «alles in Ordnung».</summary>
    public static Pruefergebnis? Pruefe(IHerstellerModul modul, Eckdaten e, IReadOnlyDictionary<string, string> ist) =>
        IstGetroffen(e) ? modul.Pruefe(e, ist) : null;

    private static bool IstGetroffen(Eckdaten e) =>
        e is { ModellId.Length: > 0, BatterieId.Length: > 0, Module: > 0 };
}
