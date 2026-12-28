using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Das letzte Ergebnis. Ein Fehler steht neben dem letzten gelungenen Backup, er ersetzt es nicht.
/// </summary>
/// <param name="Zeit">Das letzte gelungene Backup, null wenn es keines gibt.</param>
/// <param name="Abdruck">Prüfsumme der Daten vor diesem Backup, null wenn unbekannt.</param>
public sealed record Backupstand(DateTimeOffset? Zeit, string? Pfad, int Anlagen, string? Abdruck,
    IReadOnlyList<string> Warnungen, string? Fehler);

/// <summary>Die heutigen Daten im Vergleich mit dem letzten Backup.</summary>
public enum Datenlage
{
    /// <summary>Noch nicht verglichen.</summary>
    Unbekannt,
    Aktuell,
    Geaendert,

    /// <summary>Lässt sich nicht vergleichen, oder zum letzten Backup fehlen die Einzelheiten.</summary>
    Unklar,
}

/// <summary>Ob das letzte Backup noch da ist, wo es hingehört.</summary>
public enum Ziellage { Unbekannt, Da, DateiFehlt, NichtErreichbar, KeinOrdner }

/// <summary>Eine Sicherung im Zielordner, Zeit laut Dateiname.</summary>
public sealed record Zieldatei(string Pfad, DateTime Zeit, long Bytes);

/// <summary>
/// Erstellt die Sicherungen: täglich im Hintergrund und auf Knopfdruck, nie zwei gleichzeitig. Was er
/// meldet, kommt immer aus dem letzten Ergebnis. Alle Aufrufe kommen aus dem Oberflächen-Faden.
/// </summary>
public sealed partial class Backupdienst : ObservableObject, IDisposable
{
    public const int Mindestlaenge = 10;

    private const string SchluesselStand = "sicherung.stand";

    // «nein», wenn sich das zuletzt gewählte Passwort nicht ablegen liess. Im Tresor liegt dann höchstens ein altes.
    private const string SchluesselTresorGilt = "sicherung.tresor-gilt";
    private const string SchluesselAutomatisch = "sicherung.automatisch";
    private static readonly TimeSpan WartezeitBeimSchliessen = TimeSpan.FromSeconds(3);

    private readonly Dienste _dienste;
    private string? _passwort;
    private DateTime? _versuchtAm;

    // War der Ordner weg, gibt es einen weiteren Versuch, sobald er wieder da ist. Einmal am Tag.
    private bool _ordnerFehlte;
    private DateTime? _nachgeholtAm;
    private Task _lauf = Task.CompletedTask;
    private Task _arbeit = Task.CompletedTask;
    private Task _vergleich = Task.CompletedTask;
    private bool _vergleicht;
    private bool _vergleicheNochmals;
    private bool _sucht;
    private bool _sucheNochmals;
    private bool _geschlossen;

    public Backupdienst(Dienste dienste)
    {
        _dienste = dienste;
        Erstelle = (ordner, passwort) => _dienste.Sicherung.Erstelle(ordner, passwort);
        Lade();
    }

    /// <summary>Tests setzen hier einen langsamen oder scheiternden Lauf ein.</summary>
    internal Func<string, string, SicherungsErgebnis> Erstelle { get; set; }

    [ObservableProperty]
    public partial Backupstand Stand { get; private set; } = new(null, null, 0, null, [], null);

    [ObservableProperty]
    public partial bool Laeuft { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstEingerichtet))]
    public partial string? Zielordner { get; private set; }

    /// <summary>Täglich sichern, sobald die App läuft.</summary>
    [ObservableProperty]
    public partial bool Automatisch { get; private set; } = true;

    [ObservableProperty]
    public partial Datenlage Daten { get; private set; }

    [ObservableProperty]
    public partial Ziellage Ziel { get; private set; }

    /// <summary>Die Sicherungen im Zielordner, die neuste zuerst.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Zieldatei> Zieldateien { get; private set; } = [];

    /// <summary>Was die Kopfzeile zeigt. Der Haken steht nur da, wenn alles nachgesehen ist und stimmt.</summary>
    [ObservableProperty]
    public partial Sicherungsstand Kopf { get; private set; } = new("Noch nicht gesichert", false);

    /// <summary>Nur zum Öffnen einer Sicherung. Nie anzeigen und nie in ein Protokoll schreiben.</summary>
    internal string? Passwort => _passwort;

    public bool HatPasswort => _passwort is not null;

    public bool IstEingerichtet => HatPasswort && !string.IsNullOrWhiteSpace(Zielordner);

    /// <summary>Das Passwort gilt nur, bis die App schliesst.</summary>
    public bool PasswortNurSitzung { get; private set; }

    /// <summary>Gleiche Regel wie in der Sicherung: Zeichen nach NFC, Leerraum allein zählt nicht.</summary>
    public static bool IstLangGenug(string passwort) => !string.IsNullOrWhiteSpace(passwort)
        && passwort.Normalize(NormalizationForm.FormC).EnumerateRunes().Count() >= Mindestlaenge;

    /// <summary>Liest Einstellungen, Passwort und letztes Ergebnis neu.</summary>
    public void Lade()
    {
        var gemerkt = _dienste.Einstellungen.Lies(SchluesselTresorGilt) == "nein" ? null : _dienste.Tresor.Lies();
        _passwort = gemerkt ?? _passwort;
        PasswortNurSitzung = _dienste.Tresor is Sitzungstresor || (_passwort is not null && gemerkt is null);
        Zielordner = _dienste.Einstellungen.Lies(Sicherung.SchluesselZielordner);
        Automatisch = _dienste.Einstellungen.Lies(SchluesselAutomatisch) != "nein";
        Stand = LiesStand();
        MeldeKopf();
        OnPropertyChanged(nameof(IstEingerichtet));
    }

    /// <summary>Startet die tägliche Sicherung, wenn sie fällig ist. Beim Start und danach jede Minute aufrufen.</summary>
    public void Pruefe()
    {
        if (_geschlossen)
        {
            return;
        }

        var heute = _dienste.Jetzt.Date;
        var nachholen = _versuchtAm == heute;
        if (!Laeuft && Automatisch && IstEingerichtet
            && (!nachholen || (_ordnerFehlte && Ziel is (Ziellage.Da or Ziellage.DateiFehlt) && _nachgeholtAm != heute))
            && (EinzelheitenFehlen || _dienste.Sicherung.IstFaellig(Stand.Zeit)))
        {
            _nachgeholtAm = nachholen ? heute : _nachgeholtAm;
            _ = Sichere();
        }

        MeldeKopf();
    }

    // Von diesem Backup ist nicht bekannt, was darin fehlt. Ein neues klärt es.
    private bool EinzelheitenFehlen => Stand is { Zeit: not null, Abdruck: null, Fehler: null };

    /// <summary>Läuft schon eine Sicherung, kommt deren Ergebnis zurück.</summary>
    public Task Sichere()
    {
        if (Laeuft || !IstEingerichtet || _geschlossen)
        {
            return _lauf;
        }

        return _lauf = Laufe(Zielordner!, _passwort!);
    }

    /// <summary>Wartet, bis keine Sicherung mehr läuft.</summary>
    public Task WarteAuf() => _lauf;

    public void MerkePasswort(string passwort)
    {
        // Vor dem Ablegen: Bricht es ab, fragt die App lieber nochmals, als still das alte Passwort zu nehmen.
        _dienste.Einstellungen.Setze(SchluesselTresorGilt, "nein");
        _passwort = passwort;
        try
        {
            _dienste.Tresor.Merke(passwort);
            PasswortNurSitzung = _dienste.Tresor is Sitzungstresor || _dienste.Tresor.Lies() != passwort;
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            PasswortNurSitzung = true;
        }

        if (_dienste.Tresor.Lies() == passwort)
        {
            _dienste.Einstellungen.Setze(SchluesselTresorGilt, "ja");
        }

        OnPropertyChanged(nameof(IstEingerichtet));
    }

    /// <summary>
    /// Übernimmt ein Passwort für diese Sitzung, wenn keines da ist. Nach dem Wiederherstellen beginnt die App neu,
    /// das getippte Passwort soll das überdauern.
    /// </summary>
    internal void UebernimmSitzung(string? passwort)
    {
        if (_passwort is null && passwort is not null)
        {
            _passwort = passwort;
            PasswortNurSitzung = true;
            OnPropertyChanged(nameof(IstEingerichtet));
        }
    }

    public void SetzeZielordner(string ordner)
    {
        _dienste.Einstellungen.Setze(Sicherung.SchluesselZielordner, ordner);
        Zielordner = ordner;
        Ziel = Ziellage.Unbekannt;
    }

    public void SetzeAutomatisch(bool wert)
    {
        _dienste.Einstellungen.Setze(SchluesselAutomatisch, wert ? "ja" : "nein");
        Automatisch = wert;
    }

    /// <summary>«heute, 07:42», «gestern, 07:42» oder mit Datum.</summary>
    public string Zeittext(DateTimeOffset zeit)
    {
        var lokal = TimeZoneInfo.ConvertTime(zeit, _dienste.Uhr.LocalTimeZone);
        var tage = (_dienste.Jetzt.Date - lokal.Date).Days;
        var tag = tage switch
        {
            0 => "heute",
            1 => "gestern",
            _ => lokal.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
        };
        return $"{tag}, {lokal.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// Vergleicht Daten und Zielordner im Hintergrund mit dem letzten Backup.
    /// </summary>
    /// <param name="vonVorn">Was bisher bekannt war, gilt bis dahin nicht mehr.</param>
    public void Vergleiche(bool vonVorn = false)
    {
        if (vonVorn)
        {
            Daten = Datenlage.Unbekannt;
            Ziel = Ziellage.Unbekannt;
        }

        VergleicheDaten();
        SucheZiel();
    }

    /// <summary>
    /// Fällt auf, wenn seit dem letzten Backup etwas dazukam. Läuft schon ein Vergleich, folgt gleich ein zweiter:
    /// Der erste hat die letzte Änderung vielleicht verpasst.
    /// </summary>
    /// <param name="nurWennFrei">Für den Zeitgeber: Sonst käme ein langsamer Vergleich nie zum Ende.</param>
    public async void VergleicheDaten(bool nurWennFrei = false)
    {
        if (_vergleicht)
        {
            _vergleicheNochmals |= !nurWennFrei;
            return;
        }

        _vergleicheNochmals = true;

        _vergleicht = true;
        while (_vergleicheNochmals && !_geschlossen && !Laeuft && Stand.Zeit is not null)
        {
            _vergleicheNochmals = false;
            var stand = Stand;
            var arbeit = Task.Run(AbdruckOderNull);
            _vergleich = arbeit;
            var abdruck = await arbeit;
            if (!_geschlossen && stand == Stand)
            {
                Daten = abdruck is null || stand.Abdruck is null ? Datenlage.Unklar
                    : abdruck != stand.Abdruck ? Datenlage.Geaendert
                    : _vergleicheNochmals ? Datenlage.Unbekannt
                    : Datenlage.Aktuell;
            }
        }

        _vergleicht = false;
    }

    // Ein fehlendes Netzlaufwerk kann lange dauern, darum getrennt vom Vergleich der Daten.
    private async void SucheZiel()
    {
        _sucheNochmals = true;
        if (_sucht)
        {
            return;
        }

        _sucht = true;
        while (_sucheNochmals && !_geschlossen)
        {
            _sucheNochmals = false;
            var (ordner, letztes) = (Zielordner, Stand.Pfad);
            var (lage, dateien) = await Task.Run(() => Durchsuche(ordner, letztes));
            if (!_geschlossen && (ordner, letztes) == (Zielordner, Stand.Pfad))
            {
                Zieldateien = dateien;
                Ziel = lage;
            }
        }

        _sucht = false;
    }

    private (Ziellage, IReadOnlyList<Zieldatei>) Durchsuche(string? ordner, string? letztes)
    {
        if (string.IsNullOrWhiteSpace(ordner))
        {
            return (Ziellage.KeinOrdner, []);
        }

        try
        {
            // Beim Auflisten zeigt sich auch, ob der Ordner lesbar ist.
            var dateien = Finde(ordner);
            return (letztes is null || File.Exists(letztes) ? Ziellage.Da : Ziellage.DateiFehlt, dateien);
        }
        // Was auch immer der Grund ist: Das Backup liess sich nicht sehen.
        catch (Exception)
        {
            return (Ziellage.NichtErreichbar, []);
        }
    }

    private List<Zieldatei> Finde(string ordner) =>
    [
        .. _dienste.Sicherung.Vorhandene(ordner).Select(d => new Zieldatei(d.Pfad, d.Zeit, new FileInfo(d.Pfad).Length)),
    ];

    // Ohne Prüfsumme gibt es keine Entwarnung, mehr folgt daraus nicht.
    private string? AbdruckOderNull()
    {
        try
        {
            return Abdruck();
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Prüfsumme über alles, was der Installateur erfasst hat.
    private string Abdruck()
    {
        using var summe = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var a in _dienste.Anlagen.Alle().OrderBy(a => a.Id))
        {
            summe.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                a,
                Schritte = _dienste.Anlagen.Schritte(a.Id).OrderBy(s => s.Key, StringComparer.Ordinal),
                Ist = _dienste.Anlagen.Istwerte(a.Id),
                Entscheide = _dienste.Anlagen.Entscheidungen(a.Id),
                Bemerkung = _dienste.Anlagen.Bemerkung(a.Id),
                Verbindung = _dienste.Anlagen.Verbindung(a.Id),
                Fotos = _dienste.Fotos.Fotos(a.Id).OrderBy(f => f.Id),
                Kontrolle = _dienste.Kontrollen.Letzte(a.Id),
            }));
        }

        // Ohne die PDF selbst: Ein geändertes bekommt eine neue Id.
        summe.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Kunden = _dienste.Kunden.Alle().OrderBy(k => k.Id),
            Zuordnung = _dienste.Kunden.Zuordnung().OrderBy(z => z.Key),
            Verlauf = _dienste.Verlauf.Alle().OrderBy(e => e.Id),
            Aenderungen = _dienste.Aenderungen.Alle().OrderBy(a => a.Id),
            Erinnerungen = _dienste.Erinnerungen.Alle().OrderBy(e => e.Id),
            Freigaben = _dienste.Firmware.Freigaben(),
            // Ohne die Zeit: Dieselbe Firmware nochmals gelesen ist nichts Neues.
            Firmware = _dienste.Firmware.Staende().Values.Select(s => s with { Zeit = default }).OrderBy(s => s.AnlageId),
            Cloud = _dienste.CloudAnlagen.Zuordnung().OrderBy(c => c.Value).ThenBy(c => c.Key.Anbieter, StringComparer.Ordinal)
                .ThenBy(c => c.Key.Nummer),
        }));
        summe.AppendData(JsonSerializer.SerializeToUtf8Bytes(_dienste.Vorgaben.Alle()));

        // Hier steht auch, was nochmals zu prüfen und was schon bestätigt ist. Unter «sicherung.» steht nur das
        // Backup selbst, und das ändert sich mit jedem.
        summe.AppendData(JsonSerializer.SerializeToUtf8Bytes(_dienste.Einstellungen.Alle()
            .Where(e => !e.Key.StartsWith("sicherung.", StringComparison.Ordinal))));
        return Convert.ToHexString(summe.GetHashAndReset());
    }

    /// <summary>
    /// Eine laufende Sicherung hält das Schliessen nur kurz auf. Wird sie abgebrochen, gilt sie nicht als
    /// gelungen und ist beim nächsten Start wieder fällig.
    /// </summary>
    public void Dispose()
    {
        _geschlossen = true;
        try
        {
            // Auch ein Vergleich hält die Datenbank offen, und danach soll sie frei sein.
            Task.WaitAll([_arbeit, _vergleich], WartezeitBeimSchliessen);
        }
        catch (AggregateException)
        {
            // Der Fehler wäre beim nächsten Start ohnehin überholt.
        }
    }

    private async Task Laufe(string ordner, string passwort)
    {
        var beginn = _dienste.Jetzt;
        _versuchtAm = beginn.Date;
        _ordnerFehlte = false;
        Laeuft = true;
        MeldeKopf();

        // Alles bis zum gespeicherten Ergebnis läuft im Hintergrund: Schliesst die App inzwischen, geht es nicht verloren.
        var bisher = Stand;
        var arbeit = Task.Run(() =>
        {
            // Der Abdruck kommt zuerst: Was während der Sicherung dazukommt, gilt so als noch nicht gesichert.
            var abdruck = AbdruckOderNull();
            SicherungsErgebnis ergebnis;
            try
            {
                ergebnis = Erstelle(ordner, passwort);
            }
            // Was auch immer geschah: Es gibt kein Backup, und das muss dastehen.
            catch (Exception e)
            {
                ergebnis = new SicherungsErgebnis(false, null, 0, $"Die Sicherung ist fehlgeschlagen: {e.Message}");
            }

            var stand = Ergebnis(bisher, ergebnis, abdruck, beginn);
            Speichere(stand);
            return stand;
        });
        _arbeit = arbeit;
        var neu = await arbeit;
        if (_geschlossen)
        {
            return;
        }

        Stand = neu;
        Laeuft = false;
        MeldeKopf();
        Vergleiche(vonVorn: true);
    }

    private Backupstand Ergebnis(Backupstand bisher, SicherungsErgebnis ergebnis, string? abdruck, DateTimeOffset beginn)
    {
        if (!ergebnis.Erfolg)
        {
            return bisher with { Fehler = ergebnis.Fehler ?? "Die Sicherung ist fehlgeschlagen." };
        }

        var zeit = beginn;
        try
        {
            zeit = LiesLetzte() is { } gespeichert && gespeichert >= beginn ? gespeichert : beginn;
        }
        catch (Exception)
        {
            // Der Beginn genügt.
        }

        return new Backupstand(zeit, ergebnis.Pfad, ergebnis.Anlagen, abdruck, ergebnis.Warnungen ?? [], null);
    }

    private void Speichere(Backupstand stand)
    {
        try
        {
            _dienste.Einstellungen.Setze(SchluesselStand, JsonSerializer.Serialize(stand));
        }
        catch (Exception)
        {
            // Nach einem Neustart fehlen dann die Einzelheiten. Ohne Abdruck behauptet die App nichts.
        }
    }

    private Backupstand LiesStand()
    {
        var letzte = LiesLetzte();
        Backupstand? stand = null;
        try
        {
            stand = _dienste.Einstellungen.Lies(SchluesselStand) is { } text
                ? JsonSerializer.Deserialize<Backupstand>(text)
                : null;
        }
        catch (JsonException)
        {
            // Unlesbar ist wie unbekannt.
        }

        // Passt die Zeit nicht, gehören die Einzelheiten zu einem anderen Backup. Etwa wenn die App beendet wurde,
        // bevor sie das Ergebnis notieren konnte: Dann ist auch nicht bekannt, ob etwas fehlte.
        return stand is not null && stand.Zeit == letzte
            ? stand with { Warnungen = stand.Warnungen ?? [] }
            : new Backupstand(letzte, null, 0, null, [], null);
    }

    private DateTimeOffset? LiesLetzte() =>
        DateTimeOffset.TryParseExact(_dienste.Einstellungen.Lies(Sicherung.SchluesselLetzteSicherung), "O",
            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var zeit) ? zeit : null;

    partial void OnDatenChanged(Datenlage value) => MeldeKopf();

    partial void OnZielChanged(Ziellage value)
    {
        MeldeKopf();
        _ordnerFehlte |= value == Ziellage.NichtErreichbar;
        if (_ordnerFehlte && value is (Ziellage.Da or Ziellage.DateiFehlt))
        {
            Pruefe();
        }
    }

    private void MeldeKopf()
    {
        var stand = Stand;
        var gut = false;
        var text = Laeuft ? "Sicherung läuft …"
            : stand.Fehler is not null ? "Sicherung fehlgeschlagen"
            : stand.Zeit is null ? "Noch nicht gesichert"
            : stand.Warnungen.Count > 0 ? "Backup unvollständig"
            : Ziel == Ziellage.DateiFehlt ? "Letztes Backup fehlt"
            : Ziel == Ziellage.NichtErreichbar ? "Backup-Ordner nicht erreichbar"
            : Ziel == Ziellage.KeinOrdner ? "Kein Backup-Ordner"
            : Daten == Datenlage.Geaendert ? "Geändert seit dem Backup"
            : Daten == Datenlage.Unklar ? "Backup unklar"
            : null;
        if (text is null)
        {
            text = $"Backup {Zeittext(stand.Zeit!.Value)}";
            gut = Daten == Datenlage.Aktuell && Ziel == Ziellage.Da && !_dienste.Sicherung.IstFaellig(stand.Zeit);
        }

        Kopf = new Sicherungsstand(text, gut);
    }
}
