using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WrAssistent.Protokoll;

// Baut einen Dateinamen, den Windows annimmt.
internal static partial class Dateiname
{
    private const int Hoechstlaenge = 120;

    public static string Fuer(ProtokollDaten daten)
    {
        var anfang = (daten.Demo ? "DEMO_" : "") + (daten.Art == Berichtsart.Pruefung ? "Pruefbericht_" : "Protokoll_");
        var ende = "_" + daten.Erstellt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".pdf";

        var name = Ungueltig().Replace(daten.Anlage.Name.Normalize(NormalizationForm.FormC), "-");
        name = Gekuerzt(MehrereStriche().Replace(name, "-").Trim('-', '.'), Hoechstlaenge - anfang.Length - ende.Length)
            .TrimEnd('-', '.');

        if (name.Length == 0 || Reserviert().IsMatch(name))
            name = "Anlage";
        return anfang + name + ende;
    }

    // Ganze Zeichen, damit kein halbes Ersatzpaar übrig bleibt.
    private static string Gekuerzt(string name, int laenge)
    {
        var ergebnis = new StringBuilder();
        foreach (var zeichen in name.EnumerateRunes())
        {
            if (ergebnis.Length + zeichen.Utf16SequenceLength > laenge)
                break;
            ergebnis.Append(zeichen.ToString());
        }
        return ergebnis.ToString();
    }

    // Die in Windows verbotenen Zeichen, fest aufgezählt: Unter Linux wäre die Liste des Systems kürzer.
    [GeneratedRegex("""[<>:"/\\|?*\s\p{C}-[\uD800-\uDFFF]]""")]
    private static partial Regex Ungueltig();

    [GeneratedRegex("-{2,}")]
    private static partial Regex MehrereStriche();

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reserviert();
}
