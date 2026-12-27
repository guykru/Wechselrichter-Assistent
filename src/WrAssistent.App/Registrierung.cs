using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Update;

namespace WrAssistent.App;

/// <summary>
/// Der einzige Ort, an dem Ansichten angemeldet werden. Eine neue Ansicht braucht hier eine Zeile,
/// am Rahmen (HauptModell, HauptAnsicht) ändert sich nichts. Siehe docs/oberflaeche.md.
/// </summary>
public static partial class Registrierung
{
    public static Ansichtsregister Standard(Geraetezugang? zugang = null, IUpdates? updates = null)
    {
        zugang ??= new Geraetezugang();
        var register = new Ansichtsregister()
            .Bereich<StartModell, StartAnsicht>(BereichId.Anlagen, "Kunden", 10, h => new StartModell(h))
            .Seite<KundeModell, KundeAnsicht>()
            .Seite<NeueAnlageModell, NeueAnlageAnsicht>()
            .Bereich<SicherungModell, SicherungAnsicht>(BereichId.Backup, "Backup", 20, h => new SicherungModell(h))
            .Bereich<DatenschutzModell, DatenschutzAnsicht>(BereichId.Datenschutz, "Datenschutz", 30,
                h => new DatenschutzModell(h))
            .Reiter<AnlageModell, AnlageAnsicht>(ReiterId.Anlage, "Anlage", 10, (_, a) => a)
            .Reiter<EinrichtungModell, EinrichtungAnsicht>(ReiterId.Einrichtung, "Einrichtung", 20,
                (h, a) => new EinrichtungModell(h, a), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
            .Reiter<PruefungModell, PruefungAnsicht>(ReiterId.Pruefung, "Prüfung", 30, (h, a) => new PruefungModell(h, a),
                sichtbar: a => a.ModellBekannt && a.Schritte.Count > 0)
            .Reiter<AbschlussModell, AbschlussAnsicht>(ReiterId.Protokoll, "Protokoll", 40,
                (h, a) => new AbschlussModell(h, a), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
            .Reiter<AuslesenModell, AuslesenAnsicht>(ReiterId.Auslesen, "Gerät auslesen", 50,
                (h, a) => new AuslesenModell(h, a, zugang))
            .Reiter<GeraeteinfoModell, GeraeteinfoAnsicht>(ReiterId.Geraeteinfo, "Geräteinfo", 55,
                (h, a) => new GeraeteinfoModell(h, a, zugang))
            .Reiter<LiveModell, LiveAnsicht>(ReiterId.Live, "Live", 60, (h, a) => new LiveModell(h, a, zugang));
        // Auf GitHub liegt nur die normale App. Die Testversion darf sich nicht durch sie ersetzen.
#if !SCHREIBTEST
        updates ??= new GithubUpdates(Anwendung.Version);
        register.Bereich<UpdateModell, UpdateAnsicht>(BereichId.Update, "Update", 40, h => new UpdateModell(h, updates));
#endif

        MeldeSchreibenAn(register, zugang);
        return register;
    }

    // Der Rumpf liegt im Ordner Schreiben und fehlt in der normalen App. Dann entfällt auch der Aufruf.
    static partial void MeldeSchreibenAn(Ansichtsregister register, Geraetezugang zugang);
}
