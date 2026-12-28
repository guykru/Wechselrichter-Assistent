using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Cloud;
using WrAssistent.Daten;
using WrAssistent.Update;

namespace WrAssistent.App;

/// <summary>
/// Der einzige Ort, an dem Ansichten angemeldet werden. Eine neue Ansicht braucht hier eine Zeile,
/// am Rahmen (HauptModell, HauptAnsicht) ändert sich nichts. Siehe docs/oberflaeche.md.
/// </summary>
public static partial class Registrierung
{
    public static Ansichtsregister Standard(Geraetezugang? zugang = null, IUpdates? updates = null,
        IReadOnlyList<ICloudzugang>? cloud = null)
    {
        zugang ??= new Geraetezugang();
        cloud ??= [new Cloudzugang(Cloudanbieter.Deye), new Cloudzugang(Cloudanbieter.Solarman)];
        // Im Demo-Modus geht nichts ins Netz, jede Anlage hat dort ihr simuliertes Gerät.
        Geraetezugang Zugang(HauptModell h, AnlageModell a) => h.Dienste.IstDemo ? new Demozugang(h.Dienste, a) : zugang;
        var register = new Ansichtsregister()
            .Bereich<StartModell, StartAnsicht>(BereichId.Anlagen, "Kunden", 10, h => new StartModell(h))
            .Seite<KundeModell, KundeAnsicht>()
            .Seite<NeueAnlageModell, NeueAnlageAnsicht>()
            .Seite<FirmwareModell, FirmwareAnsicht>()
            .Bereich<CloudModell, CloudAnsicht>(BereichId.Cloud, "Cloud", 15, h => new CloudModell(h, cloud), imDemo: false)
            .Bereich<SicherungModell, SicherungAnsicht>(BereichId.Backup, "Backup", 20, h => new SicherungModell(h),
                imDemo: false)
            .Bereich<DatenschutzModell, DatenschutzAnsicht>(BereichId.Datenschutz, "Datenschutz", 30,
                h => new DatenschutzModell(h), imDemo: false)
            .Bereich<EinstellungenModell, EinstellungenAnsicht>(BereichId.Einstellungen, "Einstellungen", 50,
                h => new EinstellungenModell(h))
            .Seite<DemosperreModell, DemosperreAnsicht>()
            .Reiter<AnlageModell, AnlageAnsicht>(ReiterId.Anlage, "Anlage", 10, (_, a) => a)
            .Reiter<EinrichtungModell, EinrichtungAnsicht>(ReiterId.Einrichtung, "Einrichtung", 20,
                (h, a) => new EinrichtungModell(h, a), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
            .Reiter<PruefungModell, PruefungAnsicht>(ReiterId.Pruefung, "Prüfung", 30, (h, a) => new PruefungModell(h, a),
                sichtbar: a => a.ModellBekannt && a.Schritte.Count > 0)
            .Reiter<AbschlussModell, AbschlussAnsicht>(ReiterId.Protokoll, "Protokoll", 40,
                (h, a) => new AbschlussModell(h, a), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
            .Reiter<AuslesenModell, AuslesenAnsicht>(ReiterId.Auslesen, "Gerät auslesen", 50,
                (h, a) => new AuslesenModell(h, a, Zugang(h, a)))
            .Reiter<GeraeteinfoModell, GeraeteinfoAnsicht>(ReiterId.Geraeteinfo, "Geräteinfo", 55,
                (h, a) => new GeraeteinfoModell(h, a, Zugang(h, a)))
            .Reiter<KontrolleModell, KontrolleAnsicht>(ReiterId.Kontrolle, "Kontrolle", 58,
                (h, a) => new KontrolleModell(h, a, Zugang(h, a)))
            .Reiter<LiveModell, LiveAnsicht>(ReiterId.Live, "Live", 60,
                (h, a) => new LiveModell(h, a, Zugang(h, a)));
        // Auf GitHub liegt nur die normale App. Die Testversion darf sich nicht durch sie ersetzen.
#if !SCHREIBTEST
        updates ??= new GithubUpdates(Anwendung.Version);
        register.Bereich<UpdateModell, UpdateAnsicht>(BereichId.Update, "Update", 40, h => new UpdateModell(h, updates),
            imDemo: false);
#endif

        MeldeSchreibenAn(register, zugang);
        return register;
    }

    // Der Rumpf liegt im Ordner Schreiben und fehlt in der normalen App. Dann entfällt auch der Aufruf.
    static partial void MeldeSchreibenAn(Ansichtsregister register, Geraetezugang zugang);
}
