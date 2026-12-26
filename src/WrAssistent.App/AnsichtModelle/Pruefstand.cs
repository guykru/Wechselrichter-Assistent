using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Was die Prüfung mit den gespeicherten Werten einer Anlage ergibt.</summary>
/// <param name="Ist">Die Werte, die in die Prüfung eingingen.</param>
public sealed record Pruefstand(IReadOnlyDictionary<string, string> Ist, IReadOnlyList<Vorschlag> Vorschlaege,
    IReadOnlyList<string> NichtGeprueft)
{
    // Die Sperre schaltet das Gerät nach einigen Minuten selbst wieder ein. Sie ist keine Einstellung.
    private const string Sperre = "sperre";

    /// <summary>Null, solange die Eckdaten unvollständig sind. Leer hiesse, es sei alles in Ordnung.</summary>
    /// <param name="ausser">Werte, die gerade nicht gelten, weil im Feld etwas Ungültiges steht.</param>
    public static Pruefstand? Lies(Dienste dienste, Anlage anlage, IReadOnlySet<string>? ausser = null)
    {
        var ist = dienste.Anlagen.Istwerte(anlage.Id)
            .Where(i => i.SollwertId != Sperre && ausser?.Contains(i.SollwertId) != true)
            .ToDictionary(i => i.SollwertId, i => i.Wert, StringComparer.Ordinal);
        return Auswahl.Pruefe(dienste.Modul, anlage.Eckdaten, ist) is { } ergebnis
            ? new Pruefstand(ist, ergebnis.Vorschlaege, ergebnis.NichtGeprueft)
            : null;
    }

    /// <summary>
    /// Der Stand in der Liste der Anlagen. «Geprüft» heisst: Alles Ablesbare ist beurteilt und jeder
    /// Vorschlag entschieden. Was danach noch bleibt, steht dabei.
    /// </summary>
    public static string Text(Dienste dienste, Anlage anlage)
    {
        var modul = dienste.Modul;
        var schritte = Auswahl.Schritte(modul, anlage.Eckdaten);
        if (schritte.Count == 0 || Lies(dienste, anlage) is not { } stand)
        {
            return "Keine Prüfung möglich";
        }

        var satz = Auswahl.Berechne(modul, anlage.Eckdaten);
        var entscheide = dienste.Entscheide.Gueltige(anlage.Id, satz, stand.Vorschlaege);
        var offen = stand.Vorschlaege.Count(v => !entscheide.ContainsKey(v.SollwertId));
        if (offen > 0)
        {
            return offen == 1 ? "1 Vorschlag offen" : $"{offen} Vorschläge offen";
        }

        var beurteilbar = Pruefziele.Baue(schritte, satz).SelectMany(g => g.Ziele)
            .Where(z => !z.SollOffen).Select(z => z.Id).ToHashSet(StringComparer.Ordinal);
        if (stand.NichtGeprueft.Any(beurteilbar.Contains))
        {
            return "Prüfung offen";
        }

        var umstellen = stand.Vorschlaege.Count(v => entscheide[v.SollwertId].Entscheid == Entscheid.Angenommen);
        return umstellen > 0 ? $"Geprüft, {umstellen} umstellen"
            : stand.NichtGeprueft.Count > 0 ? $"Geprüft, {stand.NichtGeprueft.Count} ohne Regel"
            : "Geprüft";
    }
}
