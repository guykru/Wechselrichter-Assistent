namespace WrAssistent.Kern;

public enum Batterieart { Niedervolt, Hochvolt }

public enum RegelStatus { Bestaetigt, Offen }

public enum Stufe { Sicherheit, Fehler, Optimierung }

public record Quelle(string Dokument, string Stelle);

public record Modell(string Id, string Name, decimal LeistungKw, Batterieart Art, int GeraeteMaxA);

public record Batterietyp(string Id, string Name, Batterieart Art, int KapazitaetAh);

public record Eckdaten(string ModellId, string BatterieId, int Module, int Wp,
    decimal? CosPhi, bool WeitererWechselrichter, bool Generator);

// Ohne Wert (null) ist der Sollwert offen. Ein offener Sollwert kann trotzdem einen Wert haben,
// etwa aus einer unbestätigten Angabe. Zahlen mit Punkt, z. B. "43.6".
public record Sollwert(string Id, string? Wert, string? Einheit, RegelStatus Status,
    Quelle Quelle, string? Formel);

public record Hinweis(string Code, string Text);

public record Sollwertsatz(string Regelversion, IReadOnlyList<Sollwert> Werte,
    IReadOnlyList<Hinweis> Hinweise)
{
    // Gilt nur, solange eingerichtet wird. An einer bestehenden Anlage gibt es dazu nichts zu prüfen.
    public IReadOnlyList<Sollwert> NurEinrichtung { get; init; } = [];

    // Wofür gerechnet wurde. Ein offener Sollwert sagt selbst nicht, für welche Anlage er offen ist.
    public Eckdaten? Eckdaten { get; init; }

    public Sollwertsatz FuerEinrichtung() =>
        this with { Werte = [.. NurEinrichtung, .. Werte], NurEinrichtung = [] };
}

public record Feld(string Name, string SollwertId);

// MenueStatus sagt, ob die englischen Menünamen bestätigt sind.
public record Schritt(int Nr, string Id, string Titel, string Menue, string Seite,
    IReadOnlyList<Feld> Felder, string Grund, bool Sicherheitsrelevant, RegelStatus MenueStatus);

public record Vorschlag(string SollwertId, Stufe Stufe, string Ist, string Soll,
    string Grund, string Wirkung, string Menuepfad);

public record Pruefergebnis(IReadOnlyList<Vorschlag> Vorschlaege,
    IReadOnlyList<string> NichtGeprueft);
