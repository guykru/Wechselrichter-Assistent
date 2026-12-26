using System.Text.Json;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Entscheide zu Abweichungen, aus der Einrichtung und aus der Prüfung. Zu jedem ist festgehalten, worüber
/// entschieden wurde. Stimmt das nicht mehr, gilt er nicht, egal wer den Wert geändert hat. Wer Entscheide
/// zeigt oder druckt, liest sie darum mit <see cref="Gueltige"/> und nicht direkt aus der Datenbank.
/// </summary>
public sealed class Pruefentscheide(AnlagenSpeicher anlagen, Einstellungen einstellungen)
{
    /// <summary>Alle Entscheide, die zu den heutigen Werten und Sollwerten gehören.</summary>
    public IReadOnlyDictionary<string, Entscheidung> Gueltige(Guid anlageId, Sollwertsatz satz,
        IReadOnlyList<Vorschlag> vorschlaege)
    {
        var grundlagen = Lies(anlageId);
        var ist = anlagen.Istwerte(anlageId).ToDictionary(i => i.SollwertId, i => i.Wert, StringComparer.Ordinal);
        return anlagen.Entscheidungen(anlageId)
            .Where(e => e.Entscheid != Entscheid.Offen && grundlagen.TryGetValue(e.SollwertId, out var grundlage)
                && (vorschlaege.Any(v => v.SollwertId == e.SollwertId && Grundlage(v) == grundlage)
                    || Grundlage(ist.GetValueOrDefault(e.SollwertId), Soll(satz, e.SollwertId)) == grundlage))
            .ToDictionary(e => e.SollwertId, StringComparer.Ordinal);
    }

    /// <summary>Vor jeder Änderung eines Istwerts aufrufen, damit nie ein alter Entscheid beim neuen Wert steht.</summary>
    public void SetzeZurueck(Guid anlageId, string sollwertId)
    {
        if (anlagen.Entscheidungen(anlageId).Any(e => e.SollwertId == sollwertId && e.Entscheid != Entscheid.Offen))
        {
            anlagen.SpeichereEntscheidung(new Entscheidung(anlageId, sollwertId, Entscheid.Offen, ""));
        }
    }

    /// <summary>Ein Entscheid der Prüfung. Er gilt auch nur, solange Stufe und Grund dieselben sind.</summary>
    public void Speichere(Guid anlageId, Vorschlag vorschlag, Entscheid entscheid, string begruendung)
    {
        // Zuerst die Grundlage: Ein Entscheid ohne passende Grundlage gilt nicht.
        var grundlagen = Lies(anlageId);
        grundlagen[vorschlag.SollwertId] = Grundlage(vorschlag);
        Schreibe(anlageId, grundlagen);
        anlagen.SpeichereEntscheidung(new Entscheidung(anlageId, vorschlag.SollwertId, entscheid, begruendung));
    }

    /// <summary>
    /// Bestätigt einen Schritt der Einrichtung mit Werten und Entscheiden. Hier gibt es keinen Vorschlag,
    /// ein Entscheid gilt für den eingestellten Wert und den Sollwert.
    /// </summary>
    public void BestaetigeSchritt(Guid anlageId, string schrittId, Sollwertsatz satz, IReadOnlyList<Istwert> istwerte,
        IReadOnlyList<Entscheidung> entscheidungen)
    {
        var bisher = anlagen.Istwerte(anlageId).ToDictionary(i => i.SollwertId, i => i.Wert, StringComparer.Ordinal);
        var ueberholt = anlagen.Entscheidungen(anlageId)
            .Where(e => e.Entscheid != Entscheid.Offen && entscheidungen.All(n => n.SollwertId != e.SollwertId)
                && istwerte.Any(i => i.SollwertId == e.SollwertId && i.Wert != bisher.GetValueOrDefault(i.SollwertId)))
            .Select(e => e with { Entscheid = Entscheid.Offen, Begruendung = "" }).ToList();

        // Die Grundlagen erst danach: Scheitert das Bestätigen, gilt der bisherige Entscheid weiter.
        anlagen.BestaetigeSchritt(anlageId, schrittId, istwerte, [.. entscheidungen, .. ueberholt]);
        if (entscheidungen.Count > 0)
        {
            var grundlagen = Lies(anlageId);
            foreach (var e in entscheidungen)
            {
                grundlagen[e.SollwertId] = Grundlage(
                    istwerte.FirstOrDefault(i => i.SollwertId == e.SollwertId)?.Wert, Soll(satz, e.SollwertId));
            }

            Schreibe(anlageId, grundlagen);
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

    private static string Grundlage(Vorschlag v) => string.Join("|", v.Ist, v.Soll, v.Stufe, v.Grund);

    private static string Grundlage(string? ist, string? soll) => $"{ist}|{soll}";

    private static string? Soll(Sollwertsatz satz, string id) => satz.Werte.FirstOrDefault(w => w.Id == id)?.Wert;

    private void Schreibe(Guid anlageId, Dictionary<string, string> grundlagen) =>
        einstellungen.Setze(Schluessel(anlageId), JsonSerializer.Serialize(grundlagen));

    private static string Schluessel(Guid anlageId) => $"pruefentscheide.{anlageId:D}";

    private Dictionary<string, string> Lies(Guid anlageId)
    {
        try
        {
            return einstellungen.Lies(Schluessel(anlageId)) is { } text
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? []
                : [];
        }
        catch (JsonException)
        {
            // Unlesbar heisst: Kein Entscheid ist belegt, also sind alle wieder offen.
            return [];
        }
    }
}
