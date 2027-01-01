using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Was die Prüfung mit den gespeicherten Werten einer Anlage ergibt.</summary>
/// <param name="Ist">Die Werte, die in die Prüfung eingingen.</param>
/// <param name="NichtGeprueft">Auch die Werte aus <paramref name="Nochmals"/>.</param>
/// <param name="Nochmals">Getippt für andere Eckdaten und seither nicht bestätigt.</param>
public sealed record Pruefstand(IReadOnlyDictionary<string, string> Ist, IReadOnlyList<Vorschlag> Vorschlaege,
    IReadOnlyList<string> NichtGeprueft, IReadOnlySet<string> Nochmals)
{
    // Die Sperre schaltet das Gerät nach einigen Minuten selbst wieder ein. Sie ist keine Einstellung.
    private const string Sperre = "sperre";

    /// <summary>So beginnt <see cref="Text"/>, sobald nichts mehr zu prüfen ist.</summary>
    public const string Geprueft = "Geprüft";

    /// <summary>Null, solange die Eckdaten unvollständig sind. Leer hiesse, es sei alles in Ordnung.</summary>
    public static Pruefstand? Lies(Dienste dienste, Anlage anlage)
    {
        // Was nur bei der Anlage eingetippt ist, hat niemand am Gerät abgelesen.
        var vorgesehen = dienste.Vorgesehen.Werte(anlage.Id);
        var ist = dienste.Anlagen.Istwerte(anlage.Id)
            .Where(i => i.SollwertId != Sperre && !vorgesehen.ContainsKey(i.SollwertId))
            .ToDictionary(i => i.SollwertId, i => i.Wert, StringComparer.Ordinal);
        if (Auswahl.Pruefe(dienste.Modul, anlage.Eckdaten, ist) is not { } ergebnis)
        {
            return null;
        }

        // Nur was die Prüfung auch abfragt, sonst liesse es sich nirgends bestätigen.
        var modul = dienste.Modul;
        var felder = Pruefziele.Baue(Auswahl.Schritte(modul, anlage.Eckdaten), Auswahl.Berechne(modul, anlage.Eckdaten))
            .SelectMany(g => g.Ziele).Select(z => z.Id);
        var nochmals = dienste.Eckdatenwechsel.Nochmals(anlage.Id, anlage.Eckdaten);
        nochmals = nochmals.Intersect(felder).Except(vorgesehen.Keys).ToHashSet(StringComparer.Ordinal);
        return new Pruefstand(ist, ergebnis.Vorschlaege,
            [.. ergebnis.NichtGeprueft, .. nochmals.Except(ergebnis.NichtGeprueft)], nochmals);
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
        if (stand.Nochmals.Count > 0 || stand.NichtGeprueft.Any(beurteilbar.Contains))
        {
            return "Prüfung offen";
        }

        var umstellen = stand.Vorschlaege.Count(v => entscheide[v.SollwertId].Entscheid == Entscheid.Angenommen);
        return umstellen > 0 ? $"{Geprueft}, {umstellen} umstellen"
            : stand.NichtGeprueft.Count > 0 ? $"{Geprueft}, {stand.NichtGeprueft.Count} ohne Regel"
            : Geprueft;
    }
}
