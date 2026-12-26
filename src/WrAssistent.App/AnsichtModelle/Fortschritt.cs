using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Zelle der Fortschrittsanzeige.</summary>
public sealed record Zelle(bool Erledigt, bool Aktuell);

/// <summary>Wie weit die Einrichtung ist.</summary>
public sealed class Fortschritt
{
    /// <param name="betroffen">Bestätigte Schritte, die nochmals zu prüfen sind. Sie gelten nicht als erledigt.</param>
    public Fortschritt(IReadOnlyList<Schritt> schritte, IReadOnlyDictionary<string, Schrittstand> staende,
        IReadOnlyList<Schritt> betroffen)
    {
        Schrittstand Stand(Schritt s) => staende.GetValueOrDefault(s.Id, Schrittstand.Offen);
        bool IstErledigt(Schritt s) => Stand(s) == Schrittstand.Erledigt && !betroffen.Contains(s);

        // Wie in der Einrichtung: Zurückgestellte und nochmals zu prüfende Schritte kommen erst dran, wenn sonst nichts mehr offen ist.
        Aktuell = schritte.FirstOrDefault(s => Stand(s) == Schrittstand.Offen)
            ?? schritte.FirstOrDefault(s => !IstErledigt(s));
        Anzahl = schritte.Count;
        Erledigt = schritte.Count(IstErledigt);
        Nochmals = betroffen.Count;
        Zellen = [.. schritte.Select(s => new Zelle(IstErledigt(s), s == Aktuell))];
    }

    public IReadOnlyList<Zelle> Zellen { get; }

    public int Anzahl { get; }

    public int Erledigt { get; }

    /// <summary>Bestätigt, aber seither gelten andere Sollwerte.</summary>
    public int Nochmals { get; }

    public bool Begonnen => Erledigt + Nochmals > 0;

    /// <summary>Der nächste Schritt, null wenn alles erledigt ist oder es keine Schritte gibt.</summary>
    public Schritt? Aktuell { get; }

    public bool Fertig => Anzahl > 0 && Erledigt == Anzahl;

    public string Text => Anzahl == 0 ? "Keine Einrichtung möglich"
        : Fertig ? "Fertig"
        : Nochmals == 0 ? $"{Erledigt} von {Anzahl} Schritten"
        : Erledigt + Nochmals < Anzahl ? $"{Erledigt} von {Anzahl} Schritten, {Nochmals} nochmals prüfen"
        : Nochmals == 1 ? "1 Schritt nochmals prüfen"
        : $"{Nochmals} Schritte nochmals prüfen";
}
