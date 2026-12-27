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
        var demo = daten.Demo ? "DEMO_" : "";
        var art = daten.Art == Berichtsart.Pruefung ? "Pruefbericht" : "Protokoll";
        var tag = daten.Erstellt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var (anfang, ende) = daten.Namensform switch
        {
            Dateinamenform.Datum => ($"{demo}{tag}_", $"_{art}.pdf"),
            Dateinamenform.Kunde => (demo, $"_{art}_{tag}.pdf"),
            _ => ($"{demo}{art}_", $"_{tag}.pdf"),
        };

        var platz = Hoechstlaenge - anfang.Length - ende.Length;
        if (daten.Namensform == Dateinamenform.Kunde && !string.IsNullOrWhiteSpace(daten.Kunde))
        {
            // Beide Namen sollen erkennbar bleiben, auch wenn einer sehr lang ist.
            anfang += Teil(daten.Kunde, platz / 2, "Kunde") + "_";
            platz = Hoechstlaenge - anfang.Length - ende.Length;
        }

        return anfang + Teil(daten.Anlage.Name, platz, "Anlage") + ende;
    }

    private static string Teil(string text, int laenge, string ersatz)
    {
        var name = Ungueltig().Replace(text.Normalize(NormalizationForm.FormC), "-");
        name = Gekuerzt(MehrereStriche().Replace(name, "-").Trim('-', '.'), laenge).TrimEnd('-', '.');
        return name.Length == 0 || Reserviert().IsMatch(name) ? ersatz : name;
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
