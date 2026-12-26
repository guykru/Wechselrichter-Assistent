using System.Text.Json;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Merkt sich, mit welchen Sollwerten ein Schritt bestätigt wurde. Gelten danach andere, weil sich die Eckdaten
/// oder mit einer neuen Version der App die Regeln geändert haben, ist er nochmals zu prüfen. Die Warnung bleibt
/// auch nach einem Neustart, und sie verschwindet, wenn wieder die alten Sollwerte gelten.
/// </summary>
public sealed class Nachpruefung(Einstellungen einstellungen)
{
    // Ist der Eintrag beschädigt, weiss niemand mehr, wofür die Bestätigungen galten.
    private const string Unbekannt = "?";

    /// <summary>
    /// Vor einer Änderung der Eckdaten aufrufen, mit den bisherigen Schritten und Sollwerten. Ergänzt nur, was
    /// beim Bestätigen noch nicht notiert wurde.
    /// </summary>
    public void Merke(Guid anlageId, IReadOnlyList<Schritt> schritte, Sollwertsatz satz,
        IReadOnlyDictionary<string, Schrittstand> staende)
    {
        if (Lies(anlageId) is not { } gemerkt)
        {
            return;
        }

        var vorher = gemerkt.Count;
        foreach (var schritt in schritte.Where(s => IstErledigt(s.Id, staende)))
        {
            gemerkt.TryAdd(schritt.Id, Werte(schritt, satz));
        }

        if (gemerkt.Count != vorher)
        {
            Schreibe(anlageId, gemerkt);
        }
    }

    /// <summary>
    /// Erledigte Schritte, deren Sollwerte seit der Bestätigung anders sind. Bei einem beschädigten Eintrag alle.
    /// </summary>
    public IReadOnlyList<Schritt> Betroffen(Guid anlageId, IReadOnlyList<Schritt> schritte, Sollwertsatz satz,
        IReadOnlyDictionary<string, Schrittstand> staende)
    {
        var gemerkt = Lies(anlageId);
        return [.. schritte.Where(s => IstErledigt(s.Id, staende)
            && (gemerkt is null || (gemerkt.TryGetValue(s.Id, out var werte) && werte != Werte(s, satz))))];
    }

    /// <summary>Aufrufen, wenn der Schritt mit diesen Sollwerten bestätigt und gespeichert ist.</summary>
    public void Bestaetigt(Guid anlageId, Schritt schritt, Sollwertsatz satz,
        IReadOnlyDictionary<string, Schrittstand> staende)
    {
        var gemerkt = Lies(anlageId)
            ?? staende.Keys.Where(id => IstErledigt(id, staende)).ToDictionary(id => id, _ => Unbekannt);
        gemerkt[schritt.Id] = Werte(schritt, satz);
        Schreibe(anlageId, gemerkt);
    }

    /// <summary>Räumt nach dem Löschen einer Anlage auf.</summary>
    public void Vergiss(Guid anlageId)
    {
        if (Lies(anlageId) is null or { Count: > 0 })
        {
            Schreibe(anlageId, []);
        }
    }

    private static bool IstErledigt(string schrittId, IReadOnlyDictionary<string, Schrittstand> staende) =>
        staende.GetValueOrDefault(schrittId) == Schrittstand.Erledigt;

    // Ein offener Sollwert ist für jede Anlage «offen». Was dazu eingetippt ist, gilt trotzdem nur für dieses
    // Modell mit dieser Batterie, darum gehören sie dann dazu.
    private static string Werte(Schritt schritt, Sollwertsatz satz)
    {
        var werte = satz.FuerEinrichtung().Werte;
        var soll = schritt.Felder.Select(f => werte.FirstOrDefault(w => w.Id == f.SollwertId)).ToList();
        var text = string.Join("|", soll.Select(s => $"{s?.Wert ?? "offen"}:{s?.Status}"));
        return satz.Eckdaten is { } e && soll.Any(s => s is null or { Wert: null } or { Status: RegelStatus.Offen })
            ? $"{text}|{e.ModellId}|{e.BatterieId}|{e.Module}"
            : text;
    }

    private static string Schluessel(Guid anlageId) => $"nachpruefung.{anlageId:D}";

    /// <summary>Null, wenn der Eintrag beschädigt ist.</summary>
    private Dictionary<string, string>? Lies(Guid anlageId)
    {
        var text = einstellungen.Lies(Schluessel(anlageId));
        try
        {
            return string.IsNullOrEmpty(text) ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Schreibe(Guid anlageId, Dictionary<string, string> werte) =>
        einstellungen.Setze(Schluessel(anlageId), JsonSerializer.Serialize(werte));
}
