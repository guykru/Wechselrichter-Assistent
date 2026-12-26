using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Werte und Namen so, wie der Installateur sie liest.</summary>
public static class Anzeige
{
    /// <summary>Zahl mit Einheit, untrennbar verbunden und mit echtem Minuszeichen.</summary>
    public static string Wert(string wert, string? einheit)
    {
        var zahl = wert.StartsWith('-') ? "\u2212" + wert[1..] : wert;
        return einheit is null ? zahl : $"{zahl}\u00a0{einheit}";
    }

    /// <summary>Wie <see cref="Wert"/>. Heisst die Auswahl am Gerät wie ihr Wert («Lithium»), steht «gewählt».</summary>
    public static string Feldwert(string feld, string wert, string? einheit) =>
        feld == wert ? "gewählt" : Wert(wert, einheit);

    public static string Quelle(Quelle q) =>
        q.Dokument == "PDF" ? $"Anleitung V8, {q.Stelle}" : $"{q.Dokument} {q.Stelle}";

    /// <summary>«29.9 kW», auch wenn Windows Zahlen mit Komma schreibt.</summary>
    public static string Leistung(Modell m) =>
        $"{m.LeistungKw.ToString("0.#", CultureInfo.InvariantCulture)}\u00a0kW";

    public static string Art(Batterieart art) => art == Batterieart.Niedervolt ? "Niedervolt" : "Hochvolt";

    /// <summary>«5.1 kWh Niedervolt» wird «5.1 kWh», die Art steht schon beim Gerät.</summary>
    public static string Batterie(Batterietyp b) =>
        b.Name.Replace($" {Art(b.Art)}", "", StringComparison.Ordinal).Replace(' ', '\u00a0');

    public static string Geraet(IHerstellerModul modul, Eckdaten e) =>
        modul.Modelle.FirstOrDefault(m => m.Id == e.ModellId)?.Name
            ?? (e.ModellId.Length == 0 ? "Modell noch nicht gewählt" : "Modell unbekannt");

    /// <summary>«4 Module zu 5.1 kWh», leer bei unbekanntem Modell.</summary>
    public static string Module(IHerstellerModul modul, Eckdaten e)
    {
        var anzahl = e.Module == 1 ? "1 Modul" : $"{e.Module} Module";
        return e.Module == 0 || modul.Modelle.All(m => m.Id != e.ModellId) ? ""
            : modul.Batterien.FirstOrDefault(b => b.Id == e.BatterieId) is { } b ? $"{anzahl} zu {Batterie(b)}"
            : anzahl;
    }

    public static string Kilowattpeak(int wp) =>
        (wp / 1000m).ToString("0.0##", CultureInfo.InvariantCulture) + " kWp";
}
