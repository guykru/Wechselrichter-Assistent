using System.Text.RegularExpressions;
using WrAssistent.Kern;

namespace WrAssistent.Protokoll;

// Ist der Istwert dasselbe wie der Sollwert? Im Zweifel nein: Lieber eine Abweichung,
// die man nachprüft, als ein falsches «bestätigt».
internal static partial class Vergleich
{
    public static bool Gleich(Sollwert soll, string ist)
    {
        var a = Normal(soll.Wert!, soll.Einheit);
        var b = Normal(ist, soll.Einheit);

        // Wie in der Prüfung: Bei der Modbus-Adresse ist alles ausser 0 recht.
        if (soll.Id == "modbus.adresse")
            return Zahleneingabe.Lies(b, out var adresse) && adresse is >= 1 and <= 247
                && adresse == Math.Floor(adresse);

        return Zahleneingabe.Lies(a, out var x) && Zahleneingabe.Lies(b, out var y)
            ? x == y
            : a == b;
    }

    private static string Normal(string text, string? einheit)
    {
        var wert = text.Trim().ToLowerInvariant();
        if (einheit is not null && wert.EndsWith(einheit.ToLowerInvariant(), StringComparison.Ordinal))
            wert = wert[..^einheit.Length].TrimEnd();
        wert = LeerraumOderStrich().Replace(wert, "");
        return wert switch
        {
            "an" or "on" => "ein",
            "off" => "aus",
            "allean" or "alleon" => "alleein",
            _ => wert,
        };
    }

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex LeerraumOderStrich();
}
