using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Prüft einen abgetippten Wert, bevor er gespeichert wird.</summary>
public static class Werteingabe
{
    /// <summary>
    /// Liefert den Wert so, wie er gespeichert wird (Zahlen mit Punkt), oder einen Satz, was daran nicht
    /// stimmt. Beides ist null, wenn nichts dasteht.
    /// </summary>
    public static (string? Wert, string? Fehler) Pruefe(string text, Sollwert soll, int hoechstensA)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return (null, null);
        }

        if (!IstZahl(soll))
        {
            return (text, null);
        }

        if (!Zahleneingabe.Lies(text, out var wert))
        {
            return (null, "Das ist keine gültige Zahl.");
        }

        var fehler = soll.Id == "modbus.adresse" && (wert < 1 || wert > 247 || wert != decimal.Truncate(wert))
                ? "Die Adresse liegt zwischen 1 und 247, nie bei 0."
            : soll.Einheit is "A" or "Ah" or "Wp" && wert <= 0 ? "Der Wert muss grösser als 0 sein."
            : soll.Einheit == "A" && wert > hoechstensA ? $"Dieses Gerät kann höchstens {hoechstensA}\u00a0A."
            : soll.Einheit == "%" && Math.Abs(wert) > 100 ? "Mehr als 100\u00a0% ist nicht möglich."
            // Nur die Blindleistung (Q1, Q4) hat ein Vorzeichen.
            : soll.Einheit == "%" && wert < 0 && !soll.Id.StartsWith("qu.", StringComparison.Ordinal)
                ? "Der Wert darf nicht negativ sein."
            : null;
        return fehler is null ? (wert.ToString(CultureInfo.InvariantCulture), null) : (null, fehler);
    }

    /// <summary>«10» und «10.0» sind gleich, bei Text zählt die Grossschreibung nicht.</summary>
    public static bool Gleich(string a, string b) =>
        Zahleneingabe.Lies(a, out var x) && Zahleneingabe.Lies(b, out var y)
            ? x == y
            : string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    // «230/400 V» hat eine Einheit und ist trotzdem keine Zahl. Darum zählt zuerst der Sollwert.
    private static bool IstZahl(Sollwert soll) =>
        soll.Wert is { } wert ? Zahleneingabe.Lies(wert, out _) : soll.Einheit is not null;
}
