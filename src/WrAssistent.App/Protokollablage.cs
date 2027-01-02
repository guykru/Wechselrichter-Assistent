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
        var satz = Auswahl.Berechne(dienste.Modul, anlage.Eckdaten).FuerEinrichtung();
        var schritte = Auswahl.Schritte(dienste.Modul, anlage.Eckdaten);
        var betroffen = new Nachpruefung(dienste.Einstellungen)
            .Betroffen(anlageId, schritte, satz, dienste.Anlagen.Schritte(anlageId))
            .Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

        // Von früheren Eckdaten können Werte da sein, für die es heute kein Feld gibt. Was vom Gerät gelesen
        // ist und einen Sollwert hat, bleibt: Bei Niedervolt hat der Strom für den Betrieb kein eigenes Feld.
        var felder = schritte.SelectMany(s => s.Felder).Select(f => f.SollwertId).ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<Istwert> ist = [.. dienste.Anlagen.Istwerte(anlageId).Where(i => felder.Contains(i.SollwertId)
            || (i.Herkunft == Herkunft.Ausgelesen && satz.Werte.Any(w => w.Id == i.SollwertId)))];
        var gezeigt = ist.Select(i => i.SollwertId).ToHashSet(StringComparer.Ordinal);
        var vorschlaege = Pruefstand.Lies(dienste, anlage)?.Vorschlaege ?? [];
        var daten = Baue(Berichtsart.Einrichtung, dienste, anlage, satz, ist,
            [.. dienste.Entscheide.Gueltige(anlageId, satz, vorschlaege).Values.Where(e => gezeigt.Contains(e.SollwertId))],
            [], []);
        return daten with
        {
            Vorgesehen = dienste.Vorgesehen.Werte(anlageId).Keys.Where(gezeigt.Contains).ToHashSet(StringComparer.Ordinal),
            Schritte = [.. daten.Schritte.Select(s => s with { Nachpruefen = betroffen.Contains(s.Schritt.Id) })],
        };
    }

    /// <param name="stand">Was die Prüfung ergab. Nur diese Werte stehen im Bericht.</param>
    public static ProtokollDaten Pruefung(Dienste dienste, Anlage anlage, Sollwertsatz satz, Pruefstand stand) =>
        Baue(Berichtsart.Pruefung, dienste, anlage, satz,
            [.. dienste.Anlagen.Istwerte(anlage.Id).Where(i => stand.Ist.ContainsKey(i.SollwertId))],
            [.. dienste.Entscheide.Gueltige(anlage.Id, satz, stand.Vorschlaege).Values], stand.NichtGeprueft,
            stand.Vorschlaege);

    /// <summary>Schreibt das PDF und legt dasselbe in den Verlauf des Kunden.</summary>
    /// <returns>Null, oder warum es im Verlauf fehlt. Die Datei selbst ist dann trotzdem gespeichert.</returns>
    public static string? Speichere(Dienste dienste, ProtokollDaten daten, string ziel)
    {
        using var pdf = new MemoryStream();
        new ProtokollErsteller().Schreibe(daten, pdf);
        var inhalt = pdf.ToArray();
        Dateiablage.Schreibe(ziel, strom => strom.Write(inhalt));
        try
        {
            LegeInVerlauf(dienste, daten, inhalt);
            return null;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return $"Das PDF ist gespeichert, fehlt aber im Verlauf des Kunden: {e.Message}";
        }
    }

    internal static void LegeInVerlauf(Dienste dienste, ProtokollDaten daten, byte[] pdf) =>
        dienste.Verlauf.SpeichereProtokoll(new Verlaufseintrag(Guid.NewGuid(), null, daten.Anlage.Id,
            daten.Art == Berichtsart.Pruefung ? Verlaufsart.Pruefbericht : Verlaufsart.Einstellprotokoll,
            daten.Erstellt, Kurztext(daten), ProtokollErsteller.Dateiname(daten)), pdf);

    private static string Kurztext(ProtokollDaten daten)
    {
        if (daten.Art == Berichtsart.Einrichtung)
        {
            var erledigt = daten.Schritte.Count(s => s.Stand == Schrittstand.Erledigt && !s.Nachpruefen);
            return erledigt == daten.Schritte.Count ? $"Alle {erledigt} Schritte eingestellt."
                : $"{erledigt} von {daten.Schritte.Count} Schritten eingestellt.";
        }

        var (vorschlaege, offen) = (daten.Vorschlaege.Count, daten.NichtGeprueft.Count);
        if (vorschlaege + offen == 0)
        {
            return "Alles in Ordnung.";
        }

        var text = vorschlaege switch { 0 => "Keine Vorschläge", 1 => "1 Vorschlag", _ => $"{vorschlaege} Vorschläge" };
        return offen switch
        {
            0 => $"{text}.",
            1 => $"{text}, 1 Wert nicht geprüft.",
            _ => $"{text}, {offen} Werte nicht geprüft.",
        };
    }

    public static void Schreibe(ProtokollDaten daten, string ziel) =>
        Dateiablage.Schreibe(ziel, strom => new ProtokollErsteller().Schreibe(daten, strom));

    private static ProtokollDaten Baue(Berichtsart art, Dienste dienste, Anlage anlage, Sollwertsatz satz,
        IReadOnlyList<Istwert> ist, IReadOnlyList<Entscheidung> entscheidungen, IReadOnlyList<string> nichtGeprueft,
        IReadOnlyList<Vorschlag> vorschlaege)
    {
        var e = anlage.Eckdaten;
        var staende = dienste.Anlagen.Schritte(anlage.Id);
        var fotos = dienste.Fotos.Fotos(anlage.Id);
        return new ProtokollDaten(art,
            Firmwarevergleich.FuerBericht(anlage, dienste.Firmware.Staende().GetValueOrDefault(anlage.Id)), satz, ist, entscheidungen, fotos, dienste.Jetzt,
            [.. new Menuenamen(dienste.Einstellungen).Wende(e.ModellId, Auswahl.Schritte(dienste.Modul, e)).Select(s =>
                new SchrittMitStand(s, staende.GetValueOrDefault(s.Id, Schrittstand.Offen)))],
            dienste.Anlagen.Bemerkung(anlage.Id), nichtGeprueft, vorschlaege,
            dienste.Modul.Modelle.FirstOrDefault(m => m.Id == e.ModellId),
            dienste.Modul.Batterien.FirstOrDefault(b => b.Id == e.BatterieId),
            [.. fotos.Select(f => new FotoDatei(f.Id, dienste.Fotos.Pfad(f)))])
        {
            Demo = dienste.IstDemo,
            Firma = dienste.Firma.Lies(),
            Kunde = dienste.Kunden.Zuordnung().TryGetValue(anlage.Id, out var kunde)
                ? dienste.Kunden.Alle().FirstOrDefault(k => k.Id == kunde)?.Name : null,
            Namensform = dienste.IstDemo ? Dateinamenform.Art : dienste.Laptop.Lies().Namensform,
            Aenderungen = dienste.Aenderungen.Alle(anlage.Id),
        };
    }
}
