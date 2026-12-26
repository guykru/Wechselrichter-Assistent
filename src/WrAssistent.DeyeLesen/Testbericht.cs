using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WrAssistent.DeyeLesen;

// Text zum Vergleichen mit dem Display. Nur so werden Register von «offen» zu «bestätigt».
// Enthält keine Seriennummern und keine IP-Adresse, damit man ihn weitergeben kann.
public static partial class Testbericht
{
    public static string Schreibe(Auslesung auslesung, Livewerte? live, Registerkarte karte, DateTimeOffset zeit,
        Verbindungsangaben? angaben = null)
    {
        var text = new StringBuilder();
        var geraet = auslesung.Geraet;
        Zeile($"Lesetest vom {zeit.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)}");
        Zeile($"Registerkarte: {karte.Version}");
        Zeile($"Modell: {geraet.ModellId ?? "unbekannt"}{(geraet.ModellVonHand ? " (von Hand gewählt)" : "")}");
        Zeile($"Batterieart: {geraet.Art?.ToString() ?? "unbekannt"}");
        Zeile($"Nennleistung: {geraet.LeistungKw?.ToString("0.#", CultureInfo.InvariantCulture) ?? "unbekannt"} kW");
        Zeile($"Firmware: {geraet.Firmware}");
        Zeile("Seriennummer: ausgeblendet");
        if (angaben is not null)
        {
            Zeile($"Verbindungsart: {angaben.Art}, Modbus-Adresse {angaben.ModbusAdresse}");
            Zeile($"Logger-Firmware: {OhneNummern(angaben.LoggerFirmware) ?? "nicht angegeben"}");
        }

        Zeile("");
        Zeile("EINSTELLUNGEN, bitte den Wert vom Display daneben schreiben");
        foreach (var wert in auslesung.Werte)
        {
            var gelesen = wert.Wert is null ? wert.Hinweis : $"{wert.Wert} {wert.Einheit}".TrimEnd();
            Zeile($"{wert.SollwertId}: {gelesen} | Display: ____");
        }

        foreach (var id in karte.VonHand)
        {
            Zeile($"{id}: von Hand prüfen | Display: ____");
        }

        if (live is not null)
        {
            Zeile("");
            Zeile("LIVE, Batterie minus = lädt, Netz minus = Einspeisung");
            Zeile($"Zustand: {live.Zustand}");
            Live("Solar", live.SolarW, "W");
            Live("Batterie", live.BatterieProzent, "%");
            Live("Batterie", live.BatterieW, "W");
            Live("Netz", live.NetzW, "W");
            Live("Haus", live.HausW, "W");
            Live("Abgabe", live.AbgabeW, "W");
            Live("Auslastung", live.AuslastungProzent, "%");
        }

        Zeile("");
        Zeile("FEHLER BEIM LESEN");
        Zeile(auslesung.Fehler.Count == 0 ? "keine" : string.Join("\n", auslesung.Fehler));

        Zeile("");
        Zeile("ROHWERTE");
        foreach (var (register, wert) in auslesung.Register.OrderBy(r => r.Key))
        {
            // 3 bis 7 ist die Seriennummer. Bei fremden Geräten kann sie überall stehen.
            if (geraet.Art is null ? register is 0 or 20 or 21 : register is < 3 or > 7)
            {
                Zeile($"{register} = {wert}");
            }
        }

        return text.ToString();

        void Zeile(string inhalt) => text.Append(inhalt).Append('\n');

        void Live(string name, int? wert, string einheit) =>
            Zeile($"{name}: {(wert is { } w ? $"{w} {einheit}" : "nicht gelesen")} | Display: ____");
    }

    // Falls jemand die Seriennummer mit ins Feld der Firmware schreibt.
    private static string? OhneNummern(string? text) =>
        text is null ? null : LangeNummer().Replace(text, "(ausgeblendet)");

    [GeneratedRegex(@"\d{8,}")]
    private static partial Regex LangeNummer();
}
