using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

public enum Lesestand { Gelesen, Uneinheitlich, NichtDeutbar, NichtGelesen }

// Wert hat das Format der Regeln: Zahlen mit Punkt, «ein» und «aus». Er fehlt, wenn er nicht eindeutig ist.
public sealed record Lesewert(string SollwertId, string? Wert, string? Einheit, Lesestand Stand, string Hinweis,
    RegelStatus Status, string Roh, Quelle Quelle);

public sealed class Istwertleser(Registerkarte karte)
{
    private const ushort NichtBelegt = 0xFFFF;

    // Leer bei einem unbekannten Modell: Dort ist nicht sicher, was die Register bedeuten.
    public IReadOnlyList<Lesewert> Deute(Geraet geraet, IReadOnlyDictionary<ushort, ushort> register) =>
        geraet is { ModellId: { } modell, Art: { } art }
            ? [.. karte.Register.Select(e => Deute(e, modell, art, register))]
            : [];

    // Nur eindeutige Werte. Was fehlt, meldet die Prüfung als «nicht geprüft».
    public static IReadOnlyDictionary<string, string> FuerPruefung(IEnumerable<Lesewert> werte) =>
        werte.Where(w => w is { Stand: Lesestand.Gelesen, Wert: not null })
            .ToDictionary(w => w.SollwertId, w => w.Wert!, StringComparer.Ordinal);

    private static Lesewert Deute(Registereintrag e, string modell, Batterieart art,
        IReadOnlyDictionary<ushort, ushort> register)
    {
        if (!register.Lies(e.Start, e.Anzahl, out var roh))
        {
            return Ergebnis(null, Lesestand.NichtGelesen, "Das Gerät hat diesen Wert nicht geliefert.");
        }

        if (roh.Contains(NichtBelegt))
        {
            return Ergebnis(null, Lesestand.NichtDeutbar, "Das Gerät meldet keinen Wert.");
        }

        if (e.Deutung == Deutung.Bits)
        {
            return Ergebnis(roh.All(r => (r & e.Maske) == e.Maske) ? "alle ein" : "nicht alle ein",
                Lesestand.Gelesen, "");
        }

        var texte = roh.Select(r => Text(e, art, r)).ToList();
        if (texte.Contains(null))
        {
            return Ergebnis(null, Lesestand.NichtDeutbar, "Unbekannter Wert, bitte am Display prüfen.");
        }

        return texte.Distinct().Count() == 1
            ? Ergebnis(texte[0], Lesestand.Gelesen, "")
            : Ergebnis(null, Lesestand.Uneinheitlich, $"Verschieden eingestellt: {string.Join(", ", texte)}");

        Lesewert Ergebnis(string? wert, Lesestand stand, string hinweis) =>
            new(e.Id, wert, e.Einheit, stand, hinweis, e.Bestaetigung(modell), string.Join(" ", roh), e.Quelle);
    }

    private static string? Text(Registereintrag e, Batterieart art, ushort roh) => e.Deutung switch
    {
        // Mehr als 100 % gibt es nicht. Dann steht im Register etwas anderes, als die Karte annimmt.
        Deutung.Zahl when e.Einheit == "%" && roh > 100 => null,
        Deutung.Zahl => (roh * (art == Batterieart.Hochvolt ? e.FaktorHochvolt : 1))
            .ToString(CultureInfo.InvariantCulture),
        Deutung.Adresse => roh.ToString("00", CultureInfo.InvariantCulture),
        Deutung.Auswahl => e.Auswahl?.GetValueOrDefault((roh & e.Maske).ToString(CultureInfo.InvariantCulture)),
        _ => throw new InvalidOperationException($"{e.Id}: Deutung {e.Deutung} liefert keinen Einzeltext."),
    };
}
