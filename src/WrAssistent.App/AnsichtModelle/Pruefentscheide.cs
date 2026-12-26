using System.Text.Json;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Entscheide zu den Vorschlägen der Prüfung. Zu jedem ist festgehalten, worüber entschieden wurde
/// (Istwert, Sollwert, Stufe, Grund). Stimmt das nicht mehr, ist der Vorschlag wieder offen, egal wer
/// den Wert geändert hat: diese Seite, das Auslesen oder neue Eckdaten.
/// </summary>
public sealed class Pruefentscheide(AnlagenSpeicher anlagen, Einstellungen einstellungen)
{
    /// <summary>Die noch gültigen Entscheide. Überholte werden dabei auch in der Datenbank zurückgesetzt.</summary>
    public IReadOnlyDictionary<string, Entscheidung> Gueltige(Guid anlageId, IReadOnlyList<Vorschlag> vorschlaege)
    {
        var gueltig = new Dictionary<string, Entscheidung>(StringComparer.Ordinal);
        var entschieden = anlagen.Entscheidungen(anlageId).Where(e => e.Entscheid != Entscheid.Offen).ToList();
        if (entschieden.Count == 0)
        {
            return gueltig;
        }

        var grundlagen = Lies(anlageId);
        foreach (var e in entschieden)
        {
            if (vorschlaege.FirstOrDefault(v => v.SollwertId == e.SollwertId) is { } vorschlag
                && grundlagen.GetValueOrDefault(e.SollwertId) == Grundlage(vorschlag))
            {
                gueltig.Add(e.SollwertId, e);
            }
            else
            {
                SetzeZurueck(anlageId, e.SollwertId);
            }
        }

        return gueltig;
    }

    /// <summary>Vor jeder Änderung eines Istwerts aufrufen, damit nie ein alter Entscheid beim neuen Wert steht.</summary>
    public void SetzeZurueck(Guid anlageId, string sollwertId)
    {
        if (anlagen.Entscheidungen(anlageId).Any(e => e.SollwertId == sollwertId && e.Entscheid != Entscheid.Offen))
        {
            anlagen.SpeichereEntscheidung(new Entscheidung(anlageId, sollwertId, Entscheid.Offen, ""));
        }
    }

    public void Speichere(Guid anlageId, Vorschlag vorschlag, Entscheid entscheid, string begruendung)
    {
        // Zuerst die Grundlage: Ein Entscheid ohne passende Grundlage gilt nicht.
        var grundlagen = Lies(anlageId);
        grundlagen[vorschlag.SollwertId] = Grundlage(vorschlag);
        einstellungen.Setze(Schluessel(anlageId), JsonSerializer.Serialize(grundlagen));
        anlagen.SpeichereEntscheidung(new Entscheidung(anlageId, vorschlag.SollwertId, entscheid, begruendung));
    }

    /// <summary>Räumt nach dem Löschen einer Anlage auf.</summary>
    public void Vergiss(Guid anlageId)
    {
        if (Lies(anlageId).Count > 0)
        {
            einstellungen.Setze(Schluessel(anlageId), "{}");
        }
    }

    private static string Grundlage(Vorschlag v) => string.Join("|", v.Ist, v.Soll, v.Stufe, v.Grund);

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
