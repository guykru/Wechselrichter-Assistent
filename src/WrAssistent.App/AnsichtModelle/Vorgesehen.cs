using System.Text.Json;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Merkt sich, welche Werte bei der Anlage eingetippt wurden. Sie sagen, was eingestellt werden soll. Am Gerät
/// abgelesen hat sie noch niemand, darum zählen sie in der Prüfung nicht. Sobald der Wert in der Einrichtung
/// bestätigt, in der Prüfung eingetragen oder vom Gerät gelesen ist, gilt der Vermerk nicht mehr.
/// </summary>
public sealed class Vorgesehen(AnlagenSpeicher anlagen, Einstellungen einstellungen)
{
    /// <summary>Nach dem Speichern aufrufen, mit der Zeit des Istwerts.</summary>
    public void Merke(Guid anlageId, string sollwertId, DateTimeOffset zeit)
    {
        var gemerkt = Lies(anlageId);
        gemerkt[sollwertId] = zeit;
        Schreibe(anlageId, gemerkt);
    }

    /// <summary>Der Wert ist am Gerät abgelesen oder gelöscht.</summary>
    public void Vergiss(Guid anlageId, string sollwertId)
    {
        var gemerkt = Lies(anlageId);
        if (gemerkt.Remove(sollwertId))
        {
            Schreibe(anlageId, gemerkt);
        }
    }

    /// <summary>Räumt nach dem Löschen einer Anlage auf.</summary>
    public void Vergiss(Guid anlageId)
    {
        if (einstellungen.Lies(Schluessel(anlageId)) is not null)
        {
            Schreibe(anlageId, []);
        }
    }

    /// <summary>
    /// Die Werte, die nur vorgesehen sind. Wurde der Wert seither anders gespeichert, stimmt die Zeit nicht mehr.
    /// </summary>
    public IReadOnlyDictionary<string, Istwert> Werte(Guid anlageId)
    {
        var gemerkt = Lies(anlageId);
        return gemerkt.Count == 0 ? new Dictionary<string, Istwert>()
            : anlagen.Istwerte(anlageId)
                .Where(i => i.Herkunft == Herkunft.Abgetippt && gemerkt.TryGetValue(i.SollwertId, out var zeit) && zeit == i.Zeit)
                .ToDictionary(i => i.SollwertId, StringComparer.Ordinal);
    }

    private static string Schluessel(Guid anlageId) => $"vorgesehen.{anlageId:D}";

    private Dictionary<string, DateTimeOffset> Lies(Guid anlageId)
    {
        var text = einstellungen.Lies(Schluessel(anlageId));
        try
        {
            return text is null ? [] : JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(text) ?? [];
        }
        catch (JsonException)
        {
            // Unlesbar heisst: Von keinem Wert ist bekannt, dass er nur vorgesehen war.
            return [];
        }
    }

    private void Schreibe(Guid anlageId, Dictionary<string, DateTimeOffset> gemerkt) =>
        einstellungen.Setze(Schluessel(anlageId), JsonSerializer.Serialize(gemerkt));
}
