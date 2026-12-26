using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App;

/// <summary>
/// Der einzige Ort, an dem Ansichten angemeldet werden. Eine neue Ansicht braucht hier eine Zeile,
/// am Rahmen (HauptModell, HauptAnsicht) ändert sich nichts. Siehe docs/oberflaeche.md.
/// </summary>
public static class Registrierung
{
    public static Ansichtsregister Standard(Geraetezugang? zugang = null)
    {
        // Beide Ansichten teilen sich, was über die Verbindung schon bekannt ist.
        zugang ??= new Geraetezugang();
        return new Ansichtsregister()
            .Bereich<StartModell, StartAnsicht>(BereichId.Anlagen, "Anlagen", 10, h => new StartModell(h))
            .Bereich<SicherungModell, SicherungAnsicht>(BereichId.Backup, "Backup", 20, h => new SicherungModell(h))
            .Reiter<AnlageModell, AnlageAnsicht>(ReiterId.Anlage, "Anlage", 10, (_, a) => a)
            .Reiter<EinrichtungModell, EinrichtungAnsicht>(ReiterId.Einrichtung, "Einrichtung", 20,
                (h, a) => new EinrichtungModell(h, a), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
            .Reiter<PruefungModell, PruefungAnsicht>(ReiterId.Pruefung, "Prüfung", 30, (h, a) => new PruefungModell(h, a),
                sichtbar: a => a.ModellBekannt && a.Schritte.Count > 0)
            .Reiter<AbschlussModell, AbschlussAnsicht>(ReiterId.Protokoll, "Protokoll", 40,
                (h, a) => new AbschlussModell(h, a), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
            .Reiter<AuslesenModell, AuslesenAnsicht>(ReiterId.Auslesen, "Gerät auslesen", 50,
                (h, a) => new AuslesenModell(h, a, zugang))
            .Reiter<LiveModell, LiveAnsicht>(ReiterId.Live, "Live", 60, (h, a) => new LiveModell(h, a, zugang));
    }
}
