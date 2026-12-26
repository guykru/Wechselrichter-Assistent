using System.Globalization;
using System.Text.RegularExpressions;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Liest einen getippten Wert, bevor er gespeichert wird.</summary>
public static partial class Werteingabe
{
    /// <summary>
    /// Ein Wert, den der Installateur einstellt. Zu dem, was <see cref="Lies"/> verlangt, muss er am Gerät
    /// auch möglich sein. Beim Ablesen gilt das nicht: Dort zählt, was dasteht, auch die Adresse 0.
    /// </summary>
    public static (string? Wert, string? Fehler) Pruefe(string text, Sollwert soll, int hoechstensA)
    {
        var (wert, fehler) = Lies(text, soll.Id, soll.Einheit, Pruefziele.Art(soll).Art);
        if (wert is null || !Zahleneingabe.Lies(wert, out var zahl))
        {
            return (wert, fehler);
        }

        fehler = soll.Id == "modbus.adresse" && zahl == 0 ? "Die Adresse liegt zwischen 1 und 247, nie bei 0."
            : soll.Einheit is "A" or "Ah" or "Wp" && zahl <= 0 ? "Der Wert muss grösser als 0 sein."
            : soll.Einheit == "A" && zahl > hoechstensA ? $"Dieses Gerät kann höchstens {hoechstensA}\u00a0A."
            : null;
        return fehler is null ? (wert, null) : (null, fehler);
    }

    /// <summary>
    /// Liefert den Wert so, wie er gespeichert wird (Zahlen mit Punkt), oder einen Satz, was daran nicht
    /// stimmt. Beides ist null, wenn nichts dasteht.
    /// </summary>
    public static (string? Wert, string? Fehler) Lies(string text, string id, string? einheit, Eingabeart art)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return (null, null);
        }

        if (art == Eingabeart.Auswahl)
        {
            return (text, null);
        }

        if (art == Eingabeart.Folge)
        {
            var folge = Zahlenfolge().Match(text);
            return folge.Success
                ? ($"{folge.Groups[1].Value}/{folge.Groups[2].Value}", null)
                : (null, "Schreibe zwei Zahlen mit Schrägstrich, zum Beispiel 230/400.");
        }

        if (!Zahleneingabe.Lies(text, out var wert))
        {
            return (null, "Das ist keine gültige Zahl.");
        }

        // «1.000» kann auch tausend heissen. Nur beim Leistungsfaktor schreibt das Gerät es so.
        if (id != "pf" && Math.Abs(wert) == 1 && text.Contains("000", StringComparison.Ordinal))
        {
            return (null, "Das kann 1 oder 1000 heissen. Schreibe es ohne Punkt.");
        }

        var getippt = Einheitszeichen().Match(text).Value;
        if (getippt.Length > 0 && !Passt(getippt, einheit))
        {
            return (null, einheit is null ? "Hier gehört nur eine Zahl hin." : $"Hier gehört ein Wert in {einheit} hin.");
        }

        if (art == Eingabeart.Adresse)
        {
            return wert != decimal.Truncate(wert) || wert is < 0 or > 247
                ? (null, "Die Adresse liegt zwischen 00 und 247.")
                : (wert.ToString("00", CultureInfo.InvariantCulture), null);
        }

        // Nur Q1 und Q4 können negativ sein.
        if (wert < 0 && !id.StartsWith("qu.q", StringComparison.Ordinal))
        {
            return (null, "Der Wert darf nicht negativ sein.");
        }

        return einheit == "%" && Math.Abs(wert) > 100
            ? (null, "Mehr als 100\u00a0% ist nicht möglich.")
            : (wert.ToString(CultureInfo.InvariantCulture), null);
    }

    /// <summary>«10» und «10.0» sind gleich, bei Text zählt die Grossschreibung nicht.</summary>
    public static bool Gleich(string a, string b) =>
        Zahleneingabe.Lies(a, out var x) && Zahleneingabe.Lies(b, out var y)
            ? x == y
            : string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    // Die Solarleistung heisst am Gerät W, in den Regeln Wp.
    private static bool Passt(string getippt, string? einheit) =>
        string.Equals(getippt, einheit, StringComparison.OrdinalIgnoreCase)
        || (einheit == "Wp" && string.Equals(getippt, "W", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\A([0-9]{2,3})\s*V?\s*/\s*([0-9]{2,3})\s*V?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zahlenfolge();

    [GeneratedRegex(@"[A-Za-z%]+\z")]
    private static partial Regex Einheitszeichen();
}
