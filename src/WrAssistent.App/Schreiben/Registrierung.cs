using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Schreiben;

namespace WrAssistent.App;

public static partial class Registrierung
{
    static partial void MeldeSchreibenAn(Ansichtsregister register, Geraetezugang zugang) =>
        register.Reiter<SchreibenModell, SchreibenAnsicht>("schreiben", "Werte schreiben", 70,
            (h, a) => new SchreibenModell(h, a, zugang), a => a.ModellBekannt && a.Schritte.Count > 0, imDemo: false);
}
