using System.Text.Json;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Merkt sich, mit welchen Sollwerten ein Schritt bestätigt wurde, sobald sich die Eckdaten danach
/// ändern. So bleibt die Warnung auch nach einem Neustart, und sie verschwindet, wenn die Eckdaten
/// wieder die alten sind.
/// </summary>
public sealed class Nachpruefung(Einstellungen einstellungen)
{
    /// <summary>Vor einer Änderung der Eckdaten aufrufen, mit den bisherigen Schritten und Sollwerten.</summary>
    public void Merke(Guid anlageId, IReadOnlyList<Schritt> schritte, Sollwertsatz satz,
        IReadOnlyDictionary<string, Schrittstand> staende)
    {
        var gemerkt = Lies(anlageId);
        var vorher = gemerkt.Count;
        foreach (var schritt in schritte.Where(s => IstErledigt(s, staende)))
        {
            gemerkt.TryAdd(schritt.Id, Werte(schritt, satz));
        }

        if (gemerkt.Count != vorher)
        {
            Schreibe(anlageId, gemerkt);
        }
    }

    /// <summary>Erledigte Schritte, deren Sollwerte seit der Bestätigung anders sind.</summary>
    public IReadOnlyList<Schritt> Betroffen(Guid anlageId, IReadOnlyList<Schritt> schritte, Sollwertsatz satz,
        IReadOnlyDictionary<string, Schrittstand> staende)
    {
        var gemerkt = Lies(anlageId);
        return [.. schritte.Where(s => IstErledigt(s, staende)
            && gemerkt.TryGetValue(s.Id, out var werte) && werte != Werte(s, satz))];
    }

    /// <summary>Aufrufen, wenn der Schritt mit den aktuellen Sollwerten neu bestätigt ist.</summary>
    public void Bestaetigt(Guid anlageId, string schrittId)
    {
        var gemerkt = Lies(anlageId);
        if (gemerkt.Remove(schrittId))
        {
            Schreibe(anlageId, gemerkt);
        }
    }

    /// <summary>Räumt nach dem Löschen einer Anlage auf.</summary>
    public void Vergiss(Guid anlageId)
    {
        if (Lies(anlageId).Count > 0)
        {
            Schreibe(anlageId, []);
        }
    }

    private static bool IstErledigt(Schritt s, IReadOnlyDictionary<string, Schrittstand> staende) =>
        staende.GetValueOrDefault(s.Id) == Schrittstand.Erledigt;

    // Ein offener Sollwert ist für jede Anlage «offen». Was dazu eingetippt ist, gilt trotzdem nur für dieses
    // Modell mit dieser Batterie, darum gehören sie dann dazu.
    private static string Werte(Schritt schritt, Sollwertsatz satz)
    {
        var werte = satz.FuerEinrichtung().Werte;
        var soll = schritt.Felder.Select(f => werte.FirstOrDefault(w => w.Id == f.SollwertId)).ToList();
        var text = string.Join("|", soll.Select(s => s?.Wert ?? "offen"));
        return satz.Eckdaten is { } e && soll.Any(s => s is null or { Wert: null } or { Status: RegelStatus.Offen })
            ? $"{text}|{e.ModellId}|{e.BatterieId}|{e.Module}"
            : text;
    }

    private static string Schluessel(Guid anlageId) => $"nachpruefung.{anlageId:D}";

    private Dictionary<string, string> Lies(Guid anlageId)
    {
        var text = einstellungen.Lies(Schluessel(anlageId));
        return string.IsNullOrEmpty(text) ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? [];
    }

    private void Schreibe(Guid anlageId, Dictionary<string, string> werte) =>
        einstellungen.Setze(Schluessel(anlageId), JsonSerializer.Serialize(werte));
}
