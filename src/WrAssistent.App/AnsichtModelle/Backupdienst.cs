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
    private Task _lauf = Task.CompletedTask;
    private Task _arbeit = Task.CompletedTask;
    private Task _vergleiche = Task.CompletedTask;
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

    /// <summary>Was die Kopfzeile zeigt.</summary>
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
        if (!Laeuft && Automatisch && IstEingerichtet && _versuchtAm != heute
            && _dienste.Sicherung.IstFaellig(Stand.Zeit))
        {
            _ = Sichere();
        }

        MeldeKopf();
    }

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

    public void SetzeZielordner(string ordner)
    {
        _dienste.Einstellungen.Setze(Sicherung.SchluesselZielordner, ordner);
        Zielordner = ordner;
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
    /// Prüfsumme über alles, was der Installateur erfasst hat. Damit fällt auf, wenn seit dem letzten Backup
    /// etwas dazukam. Null, wenn sich die Daten nicht lesen lassen.
    /// </summary>
    public Task<string?> LiesAbdruck()
    {
        var vergleich = Task.Run(() =>
        {
            try
            {
                return Abdruck();
            }
            // Ohne Abdruck gibt es keine Entwarnung, mehr folgt daraus nicht.
            catch (Exception)
            {
                return null;
            }
        });
        _vergleiche = Task.WhenAll(_vergleiche, vergleich);
        return vergleich;
    }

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
            }));
        }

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
            Task.WaitAll([_arbeit, _vergleiche], WartezeitBeimSchliessen);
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
        Laeuft = true;
        MeldeKopf();

        SicherungsErgebnis ergebnis;
        string? abdruck = null;
        try
        {
            // Der Abdruck kommt zuerst: Was während der Sicherung dazukommt, gilt so als noch nicht gesichert.
            var arbeit = Task.Run(() => (Abdruck(), Erstelle(ordner, passwort)));
            _arbeit = arbeit;
            (abdruck, ergebnis) = await arbeit;
        }
        // Was auch immer geschah: Es gibt kein Backup, und das muss dastehen.
        catch (Exception e)
        {
            ergebnis = new SicherungsErgebnis(false, null, 0, $"Die Sicherung ist fehlgeschlagen: {e.Message}");
        }

        if (_geschlossen)
        {
            return;
        }

        Uebernimm(ergebnis, abdruck, beginn);
        Laeuft = false;
        MeldeKopf();
    }

    private void Uebernimm(SicherungsErgebnis ergebnis, string? abdruck, DateTimeOffset beginn)
    {
        if (!ergebnis.Erfolg)
        {
            Stand = Stand with { Fehler = ergebnis.Fehler ?? "Die Sicherung ist fehlgeschlagen." };
        }
        else
        {
            var zeit = beginn;
            try
            {
                zeit = LiesLetzte() is { } gespeichert && gespeichert >= beginn ? gespeichert : beginn;
            }
            catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
            {
                // Der Beginn genügt.
            }

            Stand = new Backupstand(zeit, ergebnis.Pfad, ergebnis.Anlagen, abdruck, ergebnis.Warnungen ?? [], null);
        }

        try
        {
            _dienste.Einstellungen.Setze(SchluesselStand, JsonSerializer.Serialize(Stand));
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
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

        // Nach dem Wiederherstellen gehören die Einzelheiten zu einem anderen Backup.
        return stand is not null && stand.Zeit == letzte
            ? stand with { Warnungen = stand.Warnungen ?? [] }
            : new Backupstand(letzte, null, 0, null, [], null);
    }

    private DateTimeOffset? LiesLetzte() =>
        DateTimeOffset.TryParseExact(_dienste.Einstellungen.Lies(Sicherung.SchluesselLetzteSicherung), "O",
            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var zeit) ? zeit : null;

    private void MeldeKopf() => Kopf =
        Laeuft ? new Sicherungsstand("Sicherung läuft …", false)
        : Stand.Fehler is not null ? new Sicherungsstand("Sicherung fehlgeschlagen", false)
        : Stand.Zeit is not { } zeit ? new Sicherungsstand("Noch nicht gesichert", false)
        : Stand.Warnungen.Count > 0 ? new Sicherungsstand("Backup unvollständig", false)
        : new Sicherungsstand($"Backup {Zeittext(zeit)}", !_dienste.Sicherung.IstFaellig(zeit));
}
