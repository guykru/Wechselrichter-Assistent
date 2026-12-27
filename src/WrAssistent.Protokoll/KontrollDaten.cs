using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.Protokoll;

/// <summary>Was der Installateur zu einer geänderten Einstellung gesagt hat. «Kenntnis» braucht kein Urteil.</summary>
public enum Aenderungsentscheid { Offen, Gewollt, Zurueckgestellt, Kenntnis }

public enum Zeilenergebnis { Gleich, Geaendert, OhneFrueheren, AmDisplay }

/// <summary>Eine Einstellung, die heute anders ist als beim früheren Stand.</summary>
public sealed record Kontrollaenderung(string Name, string Frueher, string Heute, Aenderungsentscheid Entscheid);

/// <summary>Eine Einstellung im Vergleich. Was die App nicht lesen kann, hat keine Werte.</summary>
public sealed record Kontrollzeile(string Name, string Frueher, string Heute, Zeilenergebnis Ergebnis);

public sealed record Berichtszeile(string Name, string Wert);

public sealed record Berichtsgruppe(string Titel, IReadOnlyList<Berichtszeile> Zeilen);

/// <summary>Ein Zähler des Geräts. Ohne früheren Stand sind <paramref name="Frueher"/> und <paramref name="Seither"/> leer.</summary>
public sealed record Zaehlerzeile(string Name, string Frueher, string Heute, string Seither);

/// <summary>Was der Installateur am Gerät selbst ansieht.</summary>
public sealed record Kontrollpunkt(string Text, bool Abgehakt);

/// <summary>Alles, was im Kontrollbericht steht.</summary>
/// <param name="Vergleich">Ein Satz dazu, womit die Einstellungen verglichen sind.</param>
/// <param name="NaechsteKontrolle">Null, wenn keine Erinnerung gewünscht ist.</param>
public sealed record KontrollDaten(Anlage Anlage, Modell? Modell, Batterietyp? Batterie, DateTimeOffset Erstellt,
    string Vergleich, string Ergebnis, string Bemerkung, IReadOnlyList<Kontrollaenderung> Aenderungen,
    IReadOnlyList<Kontrollzeile> Einstellungen, string Meldungstitel, IReadOnlyList<string> Meldungen,
    IReadOnlyList<Berichtsgruppe> Gruppen, IReadOnlyList<Zaehlerzeile> Zaehler, IReadOnlyList<Kontrollpunkt> Punkte,
    DateOnly? NaechsteKontrolle)
{
    /// <summary>Aus dem Demo-Modus: Jede Seite und der Dateiname tragen «DEMO».</summary>
    public bool Demo { get; init; }

    public Firma Firma { get; init; } = Firma.Leer;

    /// <summary>Wem die Anlage gehört, null ohne Kunde.</summary>
    public string? Kunde { get; init; }

    public Dateinamenform Namensform { get; init; }
}
