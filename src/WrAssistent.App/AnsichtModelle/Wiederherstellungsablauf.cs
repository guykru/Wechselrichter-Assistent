using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Die Rückfrage vor dem Tausch, mit dem geprüften Inhalt der Sicherung.</summary>
public sealed record Wiederherstellungsfrage(string Titel, string Text);

/// <summary>
/// Der Weg zurück zu einer Sicherung: Datei wählen, Passwort, prüfen, Rückfrage. Bis zur Zustimmung ist nichts
/// geändert. Es gibt ihn im Bereich «Backup» und auf der Fehlerseite beim Start.
/// </summary>
public abstract partial class Wiederherstellungsablauf : ObservableObject
{
    private bool _geschlossen;
    private int _anfrage;
    private (string Datei, string Passwort, int FehlendeFotos)? _geprueft;
    private string? _datei;

    protected abstract TimeProvider Uhr { get; }

    protected abstract IDateidialoge? Dateiauswahl { get; }

    /// <summary>Wird zuerst versucht. Null, wenn keines bekannt ist.</summary>
    protected abstract string? GemerktesPasswort { get; }

    /// <summary>Fortsetzung von «Diese Sicherung enthält 3 Anlagen».</summary>
    protected abstract string WasErsetztWird { get; }

    protected abstract void Ersetze(string datei, string passwort, int fehlendeFotos);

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
        if (Dateiauswahl is { } dialoge && await dialoge.WaehleSicherung() is { } datei)
        {
            await PruefeDatei(datei, GemerktesPasswort);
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
        Ersetze(g.Datei, g.Passwort, g.FehlendeFotos);
    }

    // Öffnet die Sicherung ganz und zeigt erst dann, was darin ist. Geändert wird hier nichts.
    protected async Task PruefeDatei(string datei, string? passwort)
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
            inhalt = await Task.Run(() => new Wiederherstellung(Uhr).Pruefe(datei, passwort));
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
        var zeit = TimeZoneInfo.ConvertTime(inhalt.Zeit, Uhr.LocalTimeZone);
        return new Wiederherstellungsfrage(
            $"Stand vom {zeit.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture)} wiederherstellen?",
            $"Diese Sicherung enthält {NenneAnlagen(inhalt.Anlagen)}{WasErsetztWird}{NenneFehlendeFotos(inhalt.FehlendeFotos)}");
    }

    protected static string NenneAnlagen(int n) => n == 1 ? "1 Anlage" : $"{n} Anlagen";

    /// <summary>Leer, wenn die Sicherung alle Fotos hat.</summary>
    internal static string NenneFehlendeFotos(int fotos) => fotos == 0 ? ""
        : fotos == 1 ? " 1 Foto fehlt schon in der Sicherung und kommt nicht zurück."
        : $" {fotos} Fotos fehlen schon in der Sicherung und kommen nicht zurück.";

    protected static async Task Versuche(Func<Task> aktion, Action<Exception> beiFehler)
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

    protected void Schliesse()
    {
        _geschlossen = true;
        Dateipasswort = "";
    }
}
