using System.Globalization;
using System.Text.Json;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Einstellung im Vergleich mit dem früheren Stand, fertig zum Anzeigen.</summary>
/// <param name="Wert">Der heutige Wert im Format der Regeln, null wenn die App ihn nicht sicher lesen kann.</param>
public sealed record Vergleichszeile(string SollwertId, string Seite, string Name, string Frueher, string Heute,
    string? Wert, Zeilenergebnis Ergebnis)
{
    public bool IstGeaendert => Ergebnis == Zeilenergebnis.Geaendert;

    public bool AmDisplay => Ergebnis == Zeilenergebnis.AmDisplay;

    public string Ort => $"{Seite}, {Name}";

    public string ErgebnisText => Ergebnis switch
    {
        Zeilenergebnis.Gleich => "Gleich",
        Zeilenergebnis.Geaendert => "Geändert",
        Zeilenergebnis.OhneFrueheren => "Kein früherer Wert",
        _ => "Am Display ansehen",
    };
}

/// <summary>Was die App bei einer Kontrolle gelesen hat. Damit vergleicht die nächste.</summary>
internal sealed record Kontrollstand(Dictionary<string, string> Werte, string Firmware, Dictionary<string, string> Zaehler)
{
    public string Schreibe() => JsonSerializer.Serialize(this);

    /// <summary>Null, wenn sich der Text nicht lesen lässt. Dann gilt die Kontrolle als die erste.</summary>
    public static Kontrollstand? Lies(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Kontrollstand>(json) is { Werte: not null, Firmware: not null, Zaehler: not null } stand
                ? stand
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal static class Kontrollvergleich
{
    private const string Inbetriebnahme = "netzladung.strom.inbetriebnahme";
    private const string Kilowattstunden = "kWh";

    /// <summary>
    /// Stellt jede Einstellung der Anlage ihrem früheren Wert gegenüber, in der Reihenfolge der Menüs. Verglichen
    /// wird nur, was eindeutig gelesen und für dieses Modell am Display bestätigt ist. Alles andere muss der
    /// Installateur am Gerät ansehen.
    /// </summary>
    /// <param name="vonHand">Einstellungen, für die es keine Quelle zum Auslesen gibt.</param>
    public static IReadOnlyList<Vergleichszeile> Baue(IReadOnlyList<Lesewert> werte,
        IReadOnlyDictionary<string, Menueort> orte, IReadOnlyDictionary<string, string> frueher,
        IReadOnlyCollection<string> vonHand)
    {
        var gelesen = werte.ToDictionary(w => w.SollwertId, StringComparer.Ordinal);
        var zeilen = new List<Vergleichszeile>();
        foreach (var (id, ort) in orte)
        {
            if (gelesen.TryGetValue(id, out var w))
            {
                zeilen.Add(Vergleiche(w, ort, frueher.GetValueOrDefault(id)));
            }
            else if (vonHand.Contains(id) && id != Inbetriebnahme)
            {
                zeilen.Add(new Vergleichszeile(id, ort.Seite, ort.Feld, "", "", null, Zeilenergebnis.AmDisplay));
            }
        }

        return zeilen;
    }

    private static Vergleichszeile Vergleiche(Lesewert w, Menueort ort, string? frueher)
    {
        var alt = frueher is null ? "" : Anzeige.Wert(frueher, w.Einheit);
        if (w is not { Stand: Lesestand.Gelesen, Wert: { } wert, Status: RegelStatus.Bestaetigt })
        {
            return new Vergleichszeile(w.SollwertId, ort.Seite, ort.Feld, alt, "", null, Zeilenergebnis.AmDisplay);
        }

        return new Vergleichszeile(w.SollwertId, ort.Seite, ort.Feld, alt, Anzeige.Wert(wert, w.Einheit), wert,
            frueher is null ? Zeilenergebnis.OhneFrueheren
            : Werteingabe.Gleich(frueher, wert) ? Zeilenergebnis.Gleich
            : Zeilenergebnis.Geaendert);
    }

    /// <summary>Was am Gerät anzusehen ist, je Seite des Menüs ein Punkt.</summary>
    public static IReadOnlyList<string> Punkte(IEnumerable<Vergleichszeile> zeilen) =>
        [.. zeilen.Where(z => z.AmDisplay).GroupBy(z => z.Seite)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(z => z.Name))}")];

    /// <param name="frueher">Die Zählerstände der letzten Kontrolle, null bei der ersten.</param>
    public static IReadOnlyList<Zaehlerzeile> Zaehler(IEnumerable<Energiezeile> energie,
        IReadOnlyDictionary<string, string>? frueher) =>
        [.. energie.Select(e =>
        {
            var alt = frueher?.GetValueOrDefault(e.Name) ?? "";
            return new Zaehlerzeile(e.Name, alt, e.Gesamt, Kwh(alt) is { } a && Kwh(e.Gesamt) is { } b && b >= a
                ? (b - a).ToString("#,0.0", CultureInfo.InvariantCulture).Replace(',', ' ') + e.Gesamt[^4..]
                : "");
        })];

    // Die Geräteinfo schreibt Tausender mit einem Abstand statt mit einem Komma.
    private static decimal? Kwh(string text) =>
        text.EndsWith(Kilowattstunden, StringComparison.Ordinal) && decimal.TryParse(
            string.Concat(text[..^Kilowattstunden.Length].Where(z => !char.IsWhiteSpace(z))),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var zahl)
            ? zahl
            : null;

    public static string Uhr(TimeSpan abweichung)
    {
        var minuten = (int)Math.Round(abweichung.Duration().TotalMinutes);
        return minuten switch
        {
            0 => "stimmt mit dem Laptop überein",
            > 24 * 60 => "geht mehr als einen Tag falsch",
            _ => $"geht {(minuten >= 60 ? $"{minuten / 60} Std. " : "")}{minuten % 60} Min. "
                + (abweichung > TimeSpan.Zero ? "vor" : "nach"),
        };
    }
}
