using System.Globalization;
using System.Text.RegularExpressions;

namespace WrAssistent.Kern;

// Liest eine abgetippte Zahl. Was man so oder so verstehen könnte, wird abgelehnt.
public static partial class Zahleneingabe
{
    public static bool Lies(string text, out decimal wert)
    {
        wert = 0;
        var treffer = Muster().Match(text.Trim());
        if (!treffer.Success)
        {
            return false;
        }

        var ganz = treffer.Groups["ganz"].Value.Replace("'", "").Replace("\u2019", "");
        var nach = treffer.Groups["nach"].Value;

        // «9.800» oder «12,000» sehen nach Tausendertrennung aus. Ausnahme ist «1.000»:
        // So schreibt das Gerät den Leistungsfaktor.
        if (nach.Length == 3 && !treffer.Groups["ganz"].Value.StartsWith('0')
            && !(ganz == "1" && nach == "000"))
        {
            return false;
        }

        var zahl = nach.Length > 0 ? $"{ganz}.{nach}" : ganz;
        if (!decimal.TryParse(zahl, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
            out var betrag))
        {
            return false;
        }

        wert = treffer.Groups["minus"].Success ? -betrag : betrag;
        return true;
    }

    // Minus auch als langes Minus oder Gedankenstrich. Tausender nur mit Apostroph.
    [GeneratedRegex("""
        ^(?<minus>[-\u2212\u2013])?
        (?<ganz>[0-9]{1,3}(?:['\u2019][0-9]{3})+|[0-9]+)
        (?:[.,](?<nach>[0-9]+))?
        (?:\s*(?:%|Ah|A|V|Wp|W))?$
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
            | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Muster();
}
