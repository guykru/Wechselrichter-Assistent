using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Stellt den Prüfbericht zusammen und schreibt ihn.</summary>
public static class Pruefbericht
{
    /// <param name="ist">Nur die Werte, die in die Prüfung eingingen.</param>
    /// <param name="entscheidungen">Nur Entscheide, die für die heutigen Werte gelten.</param>
    public static ProtokollDaten Daten(Dienste dienste, Anlage anlage, Sollwertsatz satz,
        IReadOnlyList<Schritt> schritte, IReadOnlyList<Istwert> ist, IReadOnlyList<Entscheidung> entscheidungen,
        IReadOnlyList<Vorschlag> vorschlaege, IReadOnlyList<string> nichtGeprueft)
    {
        var staende = dienste.Anlagen.Schritte(anlage.Id);
        var fotos = dienste.Fotos.Fotos(anlage.Id);
        return new ProtokollDaten(Berichtsart.Pruefung, anlage, satz, ist, entscheidungen, fotos, dienste.Jetzt,
            [.. schritte.Select(s => new SchrittMitStand(s, staende.GetValueOrDefault(s.Id)))],
            dienste.Anlagen.Bemerkung(anlage.Id), nichtGeprueft, vorschlaege,
            dienste.Modul.Modelle.FirstOrDefault(m => m.Id == anlage.Eckdaten.ModellId),
            dienste.Modul.Batterien.FirstOrDefault(b => b.Id == anlage.Eckdaten.BatterieId),
            [.. fotos.Select(f => new FotoDatei(f.Id, dienste.Fotos.Pfad(f)))]);
    }

    /// <summary>
    /// Schreibt zuerst eine Hilfsdatei daneben und ersetzt dann. Scheitert etwas, bleibt ein vorhandener
    /// Bericht, wie er war.
    /// </summary>
    public static void Schreibe(ProtokollDaten daten, string pfad)
    {
        var vorlaeufig = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(pfad))!, $"wra-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var strom = new FileStream(vorlaeufig, FileMode.CreateNew, FileAccess.Write))
            {
                new ProtokollErsteller().Schreibe(daten, strom);
                strom.Flush(flushToDisk: true);
            }

            File.Move(vorlaeufig, pfad, overwrite: true);
        }
        finally
        {
            try
            {
                File.Delete(vorlaeufig);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Der eigentliche Fehler ist wichtiger als ein Rest.
            }
        }
    }
}
