using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App;

/// <summary>Sammelt die Daten für Einstellprotokoll und Prüfbericht und legt das PDF ab.</summary>
public static class Protokollablage
{
    public static ProtokollDaten Einrichtung(Dienste dienste, Guid anlageId)
    {
        var anlage = dienste.Anlagen.Alle().FirstOrDefault(a => a.Id == anlageId)
            ?? throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr.");
        var satz = Auswahl.Berechne(dienste.Modul, anlage.Eckdaten);
        var vorschlaege = Pruefstand.Lies(dienste, anlage)?.Vorschlaege ?? [];
        return Baue(Berichtsart.Einrichtung, dienste, anlage, satz, dienste.Anlagen.Istwerte(anlageId),
            [.. dienste.Entscheide.Gueltige(anlageId, satz, vorschlaege).Values], [], []);
    }

    /// <param name="stand">Was die Prüfung ergab. Nur diese Werte stehen im Bericht.</param>
    public static ProtokollDaten Pruefung(Dienste dienste, Anlage anlage, Sollwertsatz satz, Pruefstand stand) =>
        Baue(Berichtsart.Pruefung, dienste, anlage, satz,
            [.. dienste.Anlagen.Istwerte(anlage.Id).Where(i => stand.Ist.ContainsKey(i.SollwertId))],
            [.. dienste.Entscheide.Gueltige(anlage.Id, satz, stand.Vorschlaege).Values], stand.NichtGeprueft,
            stand.Vorschlaege);

    public static void Schreibe(ProtokollDaten daten, string ziel) =>
        Dateiablage.Schreibe(ziel, strom => new ProtokollErsteller().Schreibe(daten, strom));

    private static ProtokollDaten Baue(Berichtsart art, Dienste dienste, Anlage anlage, Sollwertsatz satz,
        IReadOnlyList<Istwert> ist, IReadOnlyList<Entscheidung> entscheidungen, IReadOnlyList<string> nichtGeprueft,
        IReadOnlyList<Vorschlag> vorschlaege)
    {
        var e = anlage.Eckdaten;
        var staende = dienste.Anlagen.Schritte(anlage.Id);
        var fotos = dienste.Fotos.Fotos(anlage.Id);
        return new ProtokollDaten(art, anlage, satz, ist, entscheidungen, fotos, dienste.Jetzt,
            [.. Auswahl.Schritte(dienste.Modul, e).Select(s =>
                new SchrittMitStand(s, staende.GetValueOrDefault(s.Id, Schrittstand.Offen)))],
            dienste.Anlagen.Bemerkung(anlage.Id), nichtGeprueft, vorschlaege,
            dienste.Modul.Modelle.FirstOrDefault(m => m.Id == e.ModellId),
            dienste.Modul.Batterien.FirstOrDefault(b => b.Id == e.BatterieId),
            [.. fotos.Select(f => new FotoDatei(f.Id, dienste.Fotos.Pfad(f)))]);
    }
}
