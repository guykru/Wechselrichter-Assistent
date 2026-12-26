using System.Text.Json;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Merkt sich, für welche Eckdaten ein Wert von Hand getippt wurde, sobald sich die Eckdaten danach ändern.
/// Bis er bestätigt oder neu eingegeben ist, gilt er nicht als geprüft. Sind die Eckdaten wieder die alten,
/// gilt er wieder.
/// </summary>
public sealed class Eckdatenwechsel(AnlagenSpeicher anlagen, Einstellungen einstellungen, IHerstellerModul modul)
{
    private const string Unbekannt = "?";

    // Ohne Wp ist nicht bekannt, für welche Leistung der Wert getippt wurde.
    private sealed record Eintrag(string Grundlage, DateTimeOffset Zeit, int? Wp = null);

    /// <summary>Vor einer Änderung der Eckdaten aufrufen, mit den bisherigen.</summary>
    public void Merke(Guid anlageId, Eckdaten bisher)
    {
        var getippt = Getippte(anlageId);
        if (getippt.Count == 0)
        {
            return;
        }

        var gemerkt = Lies(anlageId, getippt);
        var grundlage = Grundlage(bisher);
        foreach (var ist in getippt)
        {
            // Der erste Wechsel zählt, ausser der Wert wurde seither neu eingegeben.
            if (gemerkt.GetValueOrDefault(ist.SollwertId)?.Zeit != ist.Zeit)
            {
                gemerkt[ist.SollwertId] = new Eintrag(grundlage(ist.SollwertId), ist.Zeit, bisher.Wp);
            }
        }

        Schreibe(anlageId, gemerkt);
    }

    /// <summary>Von Hand getippte Werte, deren Sollwert seither ein anderer ist.</summary>
    /// <param name="auchLeistung">Auch wenn seither nur die Solarleistung eine andere ist.</param>
    public IReadOnlySet<string> Nochmals(Guid anlageId, Eckdaten e, bool auchLeistung = false)
    {
        var getippt = Getippte(anlageId);
        var gemerkt = Lies(anlageId, getippt);
        var grundlage = Grundlage(e);
        return getippt.Where(i => gemerkt.GetValueOrDefault(i.SollwertId) is { } g && g.Zeit == i.Zeit
                && (g.Grundlage != grundlage(i.SollwertId) || (auchLeistung && g.Wp != e.Wp)))
            .Select(i => i.SollwertId).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Der Wert ist mit den heutigen Eckdaten bestätigt.</summary>
    public void Bestaetigt(Guid anlageId, string sollwertId)
    {
        var gemerkt = Lies(anlageId, Getippte(anlageId));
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

    private List<Istwert> Getippte(Guid anlageId) =>
        [.. anlagen.Istwerte(anlageId).Where(i => i.Herkunft == Herkunft.Abgetippt)];

    // Ein offener Sollwert hat keinen Wert, der sich unterscheidet. Darum zählt dort die Batterie selbst.
    private Func<string, string> Grundlage(Eckdaten e)
    {
        var werte = Auswahl.Berechne(modul, e).Werte.ToDictionary(w => w.Id, StringComparer.Ordinal);
        return id => werte.GetValueOrDefault(id) is { Wert: { } wert, Status: RegelStatus.Bestaetigt }
            ? $"{e.ModellId}|{wert}"
            : $"{e.ModellId}|offen|{e.BatterieId}|{e.Module}";
    }

    private static string Schluessel(Guid anlageId) => $"eckdatenwechsel.{anlageId:D}";

    private Dictionary<string, Eintrag> Lies(Guid anlageId, IReadOnlyList<Istwert> getippt)
    {
        var text = einstellungen.Lies(Schluessel(anlageId));
        try
        {
            return text is null ? [] : JsonSerializer.Deserialize<Dictionary<string, Eintrag>>(text) ?? [];
        }
        catch (JsonException)
        {
            // Unlesbar heisst: Von keinem getippten Wert ist bekannt, wofür er galt.
            return getippt.ToDictionary(i => i.SollwertId, i => new Eintrag(Unbekannt, i.Zeit), StringComparer.Ordinal);
        }
    }

    private void Schreibe(Guid anlageId, Dictionary<string, Eintrag> gemerkt) =>
        einstellungen.Setze(Schluessel(anlageId), JsonSerializer.Serialize(gemerkt));
}
