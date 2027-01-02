using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App;

/// <summary>Alles, was die Ansichtsmodelle ausserhalb der Oberfläche brauchen.</summary>
public sealed class Dienste(Datenbank db, IHerstellerModul modul, TimeProvider? uhr = null,
    IPasswortTresor? tresor = null, IFestplattenschutz? schutz = null, IPasswortTresor? cloudtresor = null,
    IPasswortTresor? geraetetresor = null) : IDisposable
{
    public IHerstellerModul Modul { get; } = modul;

    public AnlagenSpeicher Anlagen { get; } = new(db);

    public KundenSpeicher Kunden { get; } = new(db);

    public VerlaufSpeicher Verlauf { get; } = new(db);

    public ErinnerungSpeicher Erinnerungen { get; } = new(db);

    public KontrollSpeicher Kontrollen { get; } = new(db);

    public FirmwareSpeicher Firmware { get; } = new(db);

    public Aenderungsbuch Aenderungen { get; } = new(db);

    public FotoSpeicher Fotos { get; } = new(db, uhr);

    public Einstellungen Einstellungen { get; } = new(db);

    public VorgabenSpeicher Vorgaben { get; } = new(db);

    public FirmaSpeicher Firma { get; } = new(db);

    public Eckdatenwechsel Eckdatenwechsel { get; } = new(new AnlagenSpeicher(db), new Einstellungen(db), modul);

    /// <summary>Bei der Anlage eingetippte Werte, die noch niemand am Gerät abgelesen hat.</summary>
    public Vorgesehen Vorgesehen { get; } = new(new AnlagenSpeicher(db), new Einstellungen(db));

    public Pruefentscheide Entscheide { get; } = new(new AnlagenSpeicher(db), new Einstellungen(db));

    public IPasswortTresor Tresor { get; } = tresor ?? Sitzungstresor.Passend(db);

    /// <summary>Anmeldung und zuletzt abgerufene Anlagen bei Deye Cloud und Solarman.</summary>
    public Cloudablage Cloud { get; } = new(cloudtresor ?? Sitzungstresor.Passend(db, "Cloud"));

    /// <summary>Das Passwort, das der Wechselrichter vor dem Einstellen verlangt.</summary>
    public Geraetepasswort Geraetepasswort { get; } = new(geraetetresor ?? Sitzungstresor.Passend(db, "Geraet"));

    public CloudSpeicher CloudAnlagen { get; } = new(db);

    public IFestplattenschutz Schutz { get; } = schutz
        ?? (OperatingSystem.IsMacOS() ? new FileVault() : new Festplattenschutz());

    public TimeProvider Uhr { get; } = uhr ?? TimeProvider.System;

    public DateTimeOffset Jetzt => Uhr.GetLocalNow();

    public Sicherung Sicherung => new(db, Fotoordner, Uhr, Anwendung.Backupstamm);

    /// <summary>Der Ordner mit Datenbank und Fotos.</summary>
    public string Datenordner => Path.GetDirectoryName(Fotoordner)!;

    // Gefragt wird der Fotospeicher selbst: Ein falscher Ordner ergäbe Sicherungen ohne Fotos.
    private string Fotoordner => Path.GetDirectoryName(Fotos.Pfad(new Foto(Guid.Empty, Guid.Empty, "", "x", "")))!;

    /// <summary>Das sind die erfundenen Daten des Demo-Modus, nicht die echten.</summary>
    public bool IstDemo { get; init; }

    /// <summary>Verwaltet die Demo neben den echten Daten, egal welche davon gerade offen sind.</summary>
    public Demomodus Demo => new(EchterOrdner);

    /// <summary>Gilt für den Rechner, also auch in der Demo.</summary>
    public Laptop Laptop => new(EchterOrdner);

    private string EchterOrdner => IstDemo ? Path.GetDirectoryName(Datenordner)! : Datenordner;

    public void Dispose() => db.Dispose();
}
