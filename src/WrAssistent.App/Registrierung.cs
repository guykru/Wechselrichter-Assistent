using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;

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
            .Reiter<AnlageModell, AnlageAnsicht>(ReiterId.Anlage, "Anlage", 10, (_, a) => a)
            .Reiter<AuslesenModell, AuslesenAnsicht>(ReiterId.Auslesen, "Gerät auslesen", 50,
                (h, a) => new AuslesenModell(h, a, zugang))
            .Reiter<LiveModell, LiveAnsicht>(ReiterId.Live, "Live", 60, (h, a) => new LiveModell(h, a, zugang));
    }
}
