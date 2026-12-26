using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App;

/// <summary>
/// Der einzige Ort, an dem Ansichten angemeldet werden. Eine neue Ansicht braucht hier eine Zeile,
/// am Rahmen (HauptModell, HauptAnsicht) ändert sich nichts. Siehe docs/oberflaeche.md.
/// </summary>
public static class Registrierung
{
    public static Ansichtsregister Standard() => new Ansichtsregister()
        .Bereich<StartModell, StartAnsicht>(BereichId.Anlagen, "Anlagen", 10, h => new StartModell(h))
        .Bereich<SicherungModell, SicherungAnsicht>(BereichId.Backup, "Backup", 20, h => new SicherungModell(h))
        .Reiter<AnlageModell, AnlageAnsicht>(ReiterId.Anlage, "Anlage", 10, (_, a) => a)
        .Reiter<PruefungModell, PruefungAnsicht>(ReiterId.Pruefung, "Prüfung", 40, (h, a) => new PruefungModell(h, a),
            sichtbar: a => a.ModellBekannt && a.Schritte.Count > 0);
}
