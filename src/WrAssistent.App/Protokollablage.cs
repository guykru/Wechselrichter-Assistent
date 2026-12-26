using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Protokoll;

namespace WrAssistent.App;

/// <summary>Sammelt die Daten fürs Einstellprotokoll und legt das PDF ab.</summary>
public static class Protokollablage
{
    public static ProtokollDaten Stelle(Dienste dienste, Guid anlageId)
    {
        var anlage = dienste.Anlagen.Alle().FirstOrDefault(a => a.Id == anlageId)
            ?? throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr.");
        var e = anlage.Eckdaten;
        var staende = dienste.Anlagen.Schritte(anlageId);
        var fotos = dienste.Fotos.Fotos(anlageId);
        return new ProtokollDaten(Berichtsart.Einrichtung, anlage, Auswahl.Berechne(dienste.Modul, e),
            dienste.Anlagen.Istwerte(anlageId), dienste.Anlagen.Entscheidungen(anlageId), fotos, dienste.Jetzt,
            [.. Auswahl.Schritte(dienste.Modul, e).Select(s =>
                new SchrittMitStand(s, staende.GetValueOrDefault(s.Id, Schrittstand.Offen)))],
            dienste.Anlagen.Bemerkung(anlageId), [], [],
            dienste.Modul.Modelle.FirstOrDefault(m => m.Id == e.ModellId),
            dienste.Modul.Batterien.FirstOrDefault(b => b.Id == e.BatterieId),
            [.. fotos.Select(f => new FotoDatei(f.Id, dienste.Fotos.Pfad(f)))]);
    }

    /// <summary>
    /// Schreibt zuerst daneben und ersetzt das Ziel erst, wenn das PDF vollständig ist. Ein früheres
    /// Protokoll geht so bei einem Fehler nicht verloren.
    /// </summary>
    public static void Schreibe(ProtokollDaten daten, string ziel)
    {
        var vorlaeufig = $"{ziel}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var strom = new FileStream(vorlaeufig, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                new ProtokollErsteller().Schreibe(daten, strom);
                strom.Flush(flushToDisk: true);
            }

            File.Move(vorlaeufig, ziel, overwrite: true);
        }
        catch
        {
            // Der ursprüngliche Fehler zählt, nicht ein Rest, der sich nicht löschen lässt.
            try
            {
                File.Delete(vorlaeufig);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }

            throw;
        }
    }
}
