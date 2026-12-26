using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Sicherungsdatei im Zielordner.</summary>
public sealed record Sicherungsdatei(string Pfad, string Zeit, string Groesse, IRelayCommand Wiederherstellen)
{
    public string KnopfName => $"Stand vom {Zeit} wiederherstellen";
}

/// <summary>Die Rückfrage vor dem Tausch, mit dem geprüften Inhalt der Sicherung.</summary>
public sealed record Wiederherstellungsfrage(string Titel, string Text);

/// <summary>
/// Der Bereich «Backup»: Stand, Einrichtung und Wiederherstellen. «Alle Anlagen sind gesichert» steht nur da,
/// wenn das letzte Backup gelang, vollständig ist und seither nichts geändert wurde.
/// </summary>
public sealed partial class SicherungModell : ObservableObject, IUngespeichert, IDisposable
{
    private readonly HauptModell _haupt;
    private readonly Backupdienst _backup;
    private bool _geschlossen;
    private int _anfrage;
    private (string Datei, string Passwort, int FehlendeFotos)? _geprueft;
    private string? _datei;

    public SicherungModell(HauptModell haupt)
    {
        _haupt = haupt;
        _backup = haupt.Backup;
        Ordner = _backup.Zielordner;
        Automatisch = _backup.Automatisch;
        _backup.PropertyChanged += BeiAenderung;
        Laufwerkwarnung = WarneVorLaufwerk(Ordner);
        ZeigeDateien();
        _backup.Vergleiche(vonVorn: true);
    }

    // Stand

    public bool Laeuft => _backup.Laeuft;

    public bool IstEingerichtet => _backup.IstEingerichtet;

    public string Titel =>
        Laeuft ? "Sicherung läuft …"
        : _backup.Stand.Fehler is not null ? "Sicherung fehlgeschlagen"
        : _backup.Stand.Zeit is null ? "Noch nicht gesichert"
        : _backup.Stand.Warnungen.Count > 0 ? "Backup ist unvollständig"
        : _backup.Ziel switch
        {
            Ziellage.DateiFehlt => "Das letzte Backup ist nicht mehr da",
            Ziellage.NichtErreichbar => "Der Backup-Ordner ist nicht erreichbar",
            Ziellage.KeinOrdner => "Kein Backup-Ordner gewählt",
            _ => _backup.Daten switch
            {
                Datenlage.Geaendert => "Änderungen sind noch nicht gesichert",
                Datenlage.Unklar => "Unklar, ob alles gesichert ist",
                Datenlage.Aktuell when _backup.Ziel == Ziellage.Da => "Alle Anlagen sind gesichert",
                _ => "Stand wird geprüft …",
            },
        };

    public string Text
    {
        get
        {
            var stand = _backup.Stand;
            var letztes = stand.Zeit is { } zeit ? _backup.Zeittext(zeit) : null;
            if (Laeuft)
            {
                return "Du kannst inzwischen weiterarbeiten.";
            }

            if (stand.Fehler is not null)
            {
                return stand.Fehler + (letztes is null ? " Es gibt noch kein Backup."
                    : $" Letztes gelungenes Backup: {letztes}.");
            }

            if (letztes is null)
            {
                return IstEingerichtet ? "Es gibt noch kein Backup. Deine Anlagen liegen nur auf diesem Laptop."
                    : "Deine Anlagen liegen nur auf diesem Laptop. Lege ein Passwort und einen Zielordner fest.";
            }

            return $"Letztes Backup {letztes}, verschlüsselt und geprüft."
                + (IstEingerichtet ? "" : " Ohne Passwort und Zielordner entsteht kein neues.")
                + (_backup.Ziel == Ziellage.NichtErreichbar ? " Ist der Datenträger eingesteckt?"
                    : _backup.Ziel == Ziellage.Da && _backup.Daten == Datenlage.Unklar
                        ? " Zu diesem Backup fehlen Einzelheiten. Sichere jetzt, dann ist es klar." : "");
        }
    }

    public IReadOnlyList<string> Warnungen => Laeuft || _backup.Stand.Fehler is not null ? [] : _backup.Stand.Warnungen;

    public string KnopfText => Laeuft ? "Sicherung läuft …"
        : _backup.Stand.Fehler is not null ? "Erneut versuchen"
        : "Jetzt sichern";

    [RelayCommand(CanExecute = nameof(KannSichern))]
    private void JetztSichern() => _ = _backup.Sichere();

    private bool KannSichern => IstEingerichtet && !Laeuft;

    // Einrichtung

    [ObservableProperty]
    public partial bool Automatisch { get; set; }

    [ObservableProperty]
    public partial string? Ordner { get; private set; }

    [ObservableProperty]
    public partial string? Ordnerfehler { get; private set; }

    [ObservableProperty]
    public partial string? Laufwerkwarnung { get; private set; }

    [ObservableProperty]
    public partial string Passwort { get; set; } = "";

    [ObservableProperty]
    public partial string Wiederholung { get; set; } = "";

    [ObservableProperty]
    public partial bool PasswortSichtbar { get; set; }

    [ObservableProperty]
    public partial string? Passwortfehler { get; private set; }

    /// <summary>Das bestehende Passwort wird gerade geändert.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtPasswort), nameof(ZeigtAendern))]
    public partial bool AendertPasswort { get; private set; }

    public bool ZeigtPasswort => !_backup.HatPasswort || AendertPasswort;

    public bool ZeigtAendern => _backup.HatPasswort && !AendertPasswort;

    public string EinrichtungTitel => IstEingerichtet ? "Automatisch sichern" : "Backup einrichten";

    /// <summary>Sagt, wenn das Passwort beim nächsten Start nochmals nötig ist.</summary>
    public string? Passworthinweis => _backup.HatPasswort && _backup.PasswortNurSitzung
        ? "Dieser Rechner kann das Passwort nicht aufbewahren. Beim nächsten Start gibst du es nochmals ein."
        : null;

    public string? Ungespeichert => Passwort.Length > 0 || Wiederholung.Length > 0
        ? "Das getippte Backup-Passwort ist noch nicht gespeichert."
        : null;

    [RelayCommand]
    private Task WaehleOrdner() => Versuche(async () =>
    {
        if (_haupt.Dialoge is not { } dialoge || await dialoge.WaehleOrdner("Ordner für die Backups wählen") is not { } ordner)
        {
            return;
        }

        Ordner = ordner;
        Ordnerfehler = null;
        Laufwerkwarnung = WarneVorLaufwerk(ordner);
        if (IstEingerichtet && ordner != _backup.Zielordner)
        {
            // Im neuen Ordner liegt noch nichts, darum gleich sichern.
            await _backup.WarteAuf();
            _backup.SetzeZielordner(ordner);
            await _backup.Sichere();
        }
    }, e => Ordnerfehler = $"Dieser Ordner lässt sich nicht verwenden: {e.Message}");

    [RelayCommand]
    private Task Einrichten() => Versuche(async () =>
    {
        Ordnerfehler = string.IsNullOrWhiteSpace(Ordner) ? "Wähle zuerst einen Zielordner." : null;
        if ((!ZeigtPasswort || PruefePasswort()) & (Ordnerfehler is null))
        {
            _backup.SetzeZielordner(Ordner!);
            await UebernimmUndSichere(ZeigtPasswort ? Passwort : null);
        }
    }, e => Ordnerfehler = $"Nicht gespeichert: {e.Message}");

    [RelayCommand]
    private void PasswortAendern() => AendertPasswort = true;

    [RelayCommand]
    private void PasswortNichtAendern() => LeerePasswort();

    [RelayCommand]
    private Task PasswortSpeichern() => Versuche(async () =>
    {
        if (PruefePasswort())
        {
            // Ein laufendes Backup hat noch das alte Passwort, das neue braucht ein eigenes. Beim Warten kann
            // die Seite schliessen und ihre Felder leeren, darum hier schon lesen.
            var passwort = Passwort;
            await _backup.WarteAuf();
            await UebernimmUndSichere(passwort);
        }
    }, e => Passwortfehler = $"Nicht gespeichert: {e.Message}");

    private Task UebernimmUndSichere(string? passwort)
    {
        if (passwort is not null)
        {
            _backup.MerkePasswort(passwort);
            LeerePasswort();
        }

        MeldeAlles();
        return _backup.Sichere();
    }

    private void LeerePasswort()
    {
        Passwort = Wiederholung = "";
        Passwortfehler = null;
        PasswortSichtbar = false;
        AendertPasswort = false;
    }

    private bool PruefePasswort()
    {
        Passwortfehler = !Backupdienst.IstLangGenug(Passwort)
                ? $"Das Passwort braucht mindestens {Backupdienst.Mindestlaenge} Zeichen."
            : Passwort != Wiederholung ? "Die beiden Passwörter sind verschieden."
            : null;
        return Passwortfehler is null;
    }

    partial void OnPasswortChanged(string value) => Passwortfehler = null;

    partial void OnWiederholungChanged(string value) => Passwortfehler = null;

    partial void OnAutomatischChanged(bool value)
    {
        if (value != _backup.Automatisch)
        {
            _backup.SetzeAutomatisch(value);
        }
    }

    private string? WarneVorLaufwerk(string? ordner)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(ordner) && string.Equals(Path.GetPathRoot(Path.GetFullPath(ordner)),
                    Path.GetPathRoot(_haupt.Dienste.Datenordner), StringComparison.OrdinalIgnoreCase)
                ? "Dieser Ordner liegt auf demselben Laufwerk wie die Daten. Geht der Laptop kaputt oder verloren, ist " +
                  "auch das Backup weg. Ausnahme: OneDrive kopiert den Ordner in die Cloud."
                : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    // Frühere Stände

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatKeineDateien))]
    public partial IReadOnlyList<Sicherungsdatei> Dateien { get; private set; } = [];

    public bool HatKeineDateien => Dateien.Count == 0;

    public string Dateihinweis => _backup.Zielordner is null ? "Noch ist kein Zielordner gewählt."
        : _backup.Ziel == Ziellage.Unbekannt ? "Der Zielordner wird gelesen …"
        : _backup.Ziel == Ziellage.NichtErreichbar ? "Der Zielordner ist gerade nicht erreichbar."
        : "Im Zielordner liegt noch kein Backup.";

    [ObservableProperty]
    public partial bool PrueftDatei { get; private set; }

    [ObservableProperty]
    public partial bool FragtPasswort { get; private set; }

    [ObservableProperty]
    public partial string Dateipasswort { get; set; } = "";

    [ObservableProperty]
    public partial string? Wiederherstellungsfehler { get; private set; }

    [ObservableProperty]
    public partial Wiederherstellungsfrage? Bestaetigung { get; private set; }

    [RelayCommand]
    private Task AndereDatei() => Versuche(async () =>
    {
        if (_haupt.Dialoge is { } dialoge && await dialoge.WaehleSicherung() is { } datei)
        {
            await PruefeDatei(datei, _backup.Passwort);
        }
    }, e => Wiederherstellungsfehler = e.Message);

    [RelayCommand]
    private Task DateipasswortPruefen() => _datei is { } datei && Dateipasswort.Length > 0
        ? PruefeDatei(datei, Dateipasswort)
        : Task.CompletedTask;

    [RelayCommand]
    private void Abbrechen()
    {
        _anfrage++;
        _geprueft = null;
        _datei = null;
        Bestaetigung = null;
        Wiederherstellungsfehler = null;
        Dateipasswort = "";
        FragtPasswort = PrueftDatei = false;
    }

    [RelayCommand]
    private void Bestaetigen()
    {
        if (_geprueft is not { } g)
        {
            return;
        }

        Dateipasswort = "";
        _haupt.StelleWiederHer?.Invoke(g.Datei, g.Passwort, g.FehlendeFotos);
    }

    // Öffnet die Sicherung ganz und zeigt erst dann, was darin ist. Geändert wird hier nichts.
    private async Task PruefeDatei(string datei, string? passwort)
    {
        var getippt = passwort is not null && passwort == Dateipasswort;
        var text = Dateipasswort;
        Abbrechen();
        _datei = datei;
        if (passwort is null)
        {
            FragtPasswort = true;
            return;
        }

        var anfrage = _anfrage;
        PrueftDatei = true;
        SicherungsInhalt? inhalt = null;
        string? fehler = null;
        var passwortfrage = false;
        try
        {
            inhalt = await Task.Run(() => new Wiederherstellung(_haupt.Dienste.Uhr).Pruefe(datei, passwort));
        }
        catch (PasswortFalschOderBeschaedigt)
        {
            passwortfrage = true;
            fehler = getippt ? "Die Sicherung lässt sich mit diesem Passwort nicht öffnen. Es ist falsch, oder die Datei ist beschädigt."
                : "Das gespeicherte Passwort passt nicht zu dieser Sicherung. Gib das Passwort ein, das damals galt.";
        }
        // Auch Unerwartetes gehört hierher statt in einen Absturz. An den Daten ist nichts geändert.
        catch (Exception e)
        {
            fehler = e.Message;
        }

        if (_geschlossen || anfrage != _anfrage)
        {
            return;
        }

        PrueftDatei = false;
        Wiederherstellungsfehler = fehler;
        FragtPasswort = passwortfrage;
        Dateipasswort = passwortfrage && getippt ? text : "";
        if (inhalt is not null)
        {
            _geprueft = (datei, passwort, inhalt.FehlendeFotos);
            Bestaetigung = Frage(inhalt);
        }
    }

    private Wiederherstellungsfrage Frage(SicherungsInhalt inhalt)
    {
        static string Anlagen(int n) => n == 1 ? "1 Anlage" : $"{n} Anlagen";
        var zeit = TimeZoneInfo.ConvertTime(inhalt.Zeit, _haupt.Dienste.Uhr.LocalTimeZone);
        return new Wiederherstellungsfrage(
            $"Stand vom {zeit.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture)} wiederherstellen?",
            $"In dieser Sicherung sind {Anlagen(inhalt.Anlagen)}, jetzt hat die App {Anlagen(_haupt.Anlagen.Count)}. " +
            "Der heutige Stand wird ganz ersetzt. Die App legt davon vorher eine Kopie im Datenordner ab." + NenneFehlendeFotos(inhalt.FehlendeFotos));
    }

    /// <summary>Leer, wenn die Sicherung alle Fotos hat.</summary>
    internal static string NenneFehlendeFotos(int fotos) => fotos == 0 ? ""
        : fotos == 1 ? " 1 Foto fehlt schon in der Sicherung und kommt nicht zurück."
        : $" {fotos} Fotos fehlen schon in der Sicherung und kommen nicht zurück.";

    private void ZeigeDateien() => Dateien =
    [
        .. _backup.Zieldateien.Select(d => new Sicherungsdatei(d.Pfad,
            d.Zeit.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture), Groesse(d.Bytes),
            new AsyncRelayCommand(() => PruefeDatei(d.Pfad, _backup.Passwort)))),
    ];

    private static string Groesse(long bytes) => bytes < 1_000_000
        ? $"{Math.Max(1, bytes / 1000)}\u00a0kB"
        : $"{(bytes / 1_000_000m).ToString("0.0", CultureInfo.InvariantCulture)}\u00a0MB";

    private void BeiAenderung(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Backupdienst.Zieldateien))
        {
            ZeigeDateien();
        }

        MeldeAlles();
    }

    private void MeldeAlles()
    {
        foreach (var name in new[]
                 {
                     nameof(Laeuft), nameof(IstEingerichtet), nameof(Titel), nameof(Text), nameof(Warnungen),
                     nameof(KnopfText), nameof(ZeigtPasswort), nameof(ZeigtAendern), nameof(EinrichtungTitel),
                     nameof(Passworthinweis), nameof(Dateihinweis),
                 })
        {
            OnPropertyChanged(name);
        }

        JetztSichernCommand.NotifyCanExecuteChanged();
    }

    private static async Task Versuche(Func<Task> aktion, Action<Exception> beiFehler)
    {
        try
        {
            await aktion();
        }
        // Auch die Dateiauswahl von Windows kann scheitern. Eine Ausnahme hier beendete die App.
        catch (Exception e)
        {
            beiFehler(e);
        }
    }

    public void Dispose()
    {
        _geschlossen = true;
        _backup.PropertyChanged -= BeiAenderung;
        Passwort = Wiederholung = Dateipasswort = "";
    }
}
