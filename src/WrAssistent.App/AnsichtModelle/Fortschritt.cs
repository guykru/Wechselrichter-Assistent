using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Zelle der Fortschrittsanzeige.</summary>
public sealed record Zelle(bool Erledigt, bool Aktuell);

/// <summary>Wie weit die Einrichtung ist.</summary>
public sealed class Fortschritt
{
    public Fortschritt(IReadOnlyList<Schritt> schritte, IReadOnlyDictionary<string, Schrittstand> staende)
    {
        Schrittstand Stand(Schritt s) => staende.GetValueOrDefault(s.Id, Schrittstand.Offen);

        // Zurückgestellte Schritte kommen erst dran, wenn sonst nichts mehr offen ist.
        Aktuell = schritte.FirstOrDefault(s => Stand(s) == Schrittstand.Offen)
            ?? schritte.FirstOrDefault(s => Stand(s) == Schrittstand.Spaeter);
        Anzahl = schritte.Count;
        Erledigt = schritte.Count(s => Stand(s) == Schrittstand.Erledigt);
        Zellen = [.. schritte.Select(s => new Zelle(Stand(s) == Schrittstand.Erledigt, s == Aktuell))];
    }

    public IReadOnlyList<Zelle> Zellen { get; }

    public int Anzahl { get; }

    public int Erledigt { get; }

    /// <summary>Der nächste Schritt, null wenn alles erledigt ist oder es keine Schritte gibt.</summary>
    public Schritt? Aktuell { get; }

    public bool Fertig => Anzahl > 0 && Erledigt == Anzahl;

    public string Text => Anzahl == 0 ? "Keine Einrichtung möglich"
        : Fertig ? "Fertig"
        : $"{Erledigt} von {Anzahl} Schritten";
}
