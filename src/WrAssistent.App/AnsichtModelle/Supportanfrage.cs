using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Eine fertige Anfrage an den Deye-Support zur Firmware einer Anlage. Die App verschickt nichts: Sie kopiert den Text
/// oder gibt ihn dem E-Mail-Programm. Der Kunde kommt darin nicht vor.
/// </summary>
public sealed partial class Supportanfrage : ObservableObject
{
    /// <summary>Quelle: Deye-Handbuch SUN-3-12K-SG05LP3-EU-SM2, siehe docs/plan-firmware.md.</summary>
    public const string Vorgabeadresse = "service@deye.com.cn";

    private const string Adressschluessel = "firmware.support";
    private const string Demohinweis = "DEMO: Dieses Gerät gibt es nicht, alle Angaben sind erfunden.\n\n";

    // Längere Adressen nimmt Windows nicht zuverlässig an.
    private const int LaengsteAdresse = 2000;

    private readonly HauptModell _haupt;
    private readonly Action _schliesse;
    private readonly Dictionary<string, string> _texte;
    private readonly Dictionary<string, string> _vorlagen;
    private string _sprache = "en";

    public Supportanfrage(HauptModell haupt, Anlage anlage, Firmwarestand? stand, Action schliesse)
    {
        _haupt = haupt;
        _schliesse = schliesse;
        Anlagenname = anlage.Name;
        Seriennummer = anlage.Seriennummer.Trim() is { Length: > 0 } nummer ? nummer : stand?.Seriennummer ?? "";
        Hinweis = string.Join(" ", new[]
        {
            Seriennummer.Length > 0 ? null : "Die Seriennummer fehlt. Trage sie bei der Anlage ein, Deye braucht sie.",
            stand is not null ? null : "Die Firmware ist noch nicht gelesen. Lies sie unter «Geräteinfo», oder schreibe sie vom Display ab.",
        }.OfType<string>()) is { Length: > 0 } text ? text : null;

        var dienste = haupt.Dienste;
        var modell = dienste.Modul.Modelle.FirstOrDefault(m => m.Id == (stand?.ModellId ?? anlage.Eckdaten.ModellId));
        var firma = dienste.Firma.Lies();
        _vorlagen = new()
        {
            ["en"] = Vorsatz() + Englisch(anlage.Geraetetyp.Trim(), modell, Seriennummer, stand, firma),
            ["de"] = Vorsatz() + Deutsch(anlage.Geraetetyp.Trim(), modell, Seriennummer, stand, firma),
        };
        _texte = new(_vorlagen);
        Text = _texte[_sprache];
        Adresse = dienste.Einstellungen.Lies(Adressschluessel) ?? Vorgabeadresse;
        Sprachen =
        [
            new Wahl("en", "Englisch", "", Waehle) { Gewaehlt = true },
            new Wahl("de", "Deutsch", "", Waehle),
        ];

        string Vorsatz() => haupt.IstDemo ? Demohinweis : "";
    }

    public string Anlagenname { get; }

    public string Titel => $"Anfrage an Deye zu «{Anlagenname}»";

    public string Seriennummer { get; }

    /// <summary>Was in der Anfrage noch fehlt, sonst null.</summary>
    public string? Hinweis { get; }

    public IReadOnlyList<Wahl> Sprachen { get; }

    [ObservableProperty]
    public partial string Adresse { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; }

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    /// <summary>Was zuletzt geklappt hat.</summary>
    [ObservableProperty]
    public partial string? Erledigt { get; private set; }

    /// <summary>Der Text ist von Hand geändert und noch nirgends hingegeben.</summary>
    public bool IstGeaendert => Erledigt is null && _texte.Any(t => t.Value != _vorlagen[t.Key]);

    public string Betreff => (_sprache == "en" ? "Firmware inquiry" : "Anfrage zur Firmware")
        + (Seriennummer.Length > 0 ? $", SN {Seriennummer}" : "");

    partial void OnTextChanged(string value)
    {
        // Im Konstruktor und beim Umschalten steht der Text schon so da.
        if (_texte[_sprache] != value)
        {
            _texte[_sprache] = value;
            Erledigt = null;
        }
    }

    partial void OnAdresseChanged(string value) => Fehler = null;

    private void Waehle(string sprache)
    {
        foreach (var andere in Sprachen?.Where(s => s.Id != sprache) ?? [])
        {
            andere.Gewaehlt = false;
        }

        _sprache = sprache;
        Text = _texte[sprache];
        OnPropertyChanged(nameof(Betreff));
    }

    [RelayCommand]
    private void Schliessen() => _schliesse();

    [RelayCommand]
    private async Task Kopieren()
    {
        Fehler = null;
        Erledigt = null;
        try
        {
            if (_haupt.Dialoge is { } dialoge)
            {
                await dialoge.Kopiere(Text);
                Erledigt = "Der Text ist kopiert. Füge ihn in deine E-Mail ein.";
            }
        }
        // Eine gesperrte Zwischenablage soll die App nicht beenden.
        catch (Exception e)
        {
            Fehler = $"Der Text ist nicht kopiert. Markiere ihn und kopiere ihn von Hand. ({e.Message})";
        }
    }

    [RelayCommand]
    private async Task EmailOeffnen()
    {
        Fehler = null;
        Erledigt = null;
        if (_haupt.IstDemo)
        {
            Fehler = "Im Demo-Modus öffnet die App kein E-Mail-Programm, damit nichts Erfundenes an Deye geht.";
            return;
        }

        var an = Adresse.Trim();
        if (!IstAdresse(an))
        {
            Fehler = "Prüfe die E-Mail-Adresse.";
            return;
        }

        var adresse = $"mailto:{an}?subject={Uri.EscapeDataString(Betreff)}&body={Uri.EscapeDataString(Text.ReplaceLineEndings("\r\n"))}";
        if (adresse.Length > LaengsteAdresse)
        {
            Fehler = "Der Text ist zu lang für das E-Mail-Programm. Kopiere ihn und füge ihn dort ein.";
            return;
        }

        try
        {
            if (_haupt.Dialoge is not { } dialoge || !await dialoge.OeffneAdresse(new Uri(adresse)))
            {
                Fehler = "Es liess sich kein E-Mail-Programm öffnen. Kopiere den Text und füge ihn dort ein, wo du E-Mails schreibst.";
                return;
            }

            Erledigt = "Die E-Mail ist vorbereitet. Prüfe sie im E-Mail-Programm und schicke sie dort selbst ab.";
        }
        catch (Exception e)
        {
            Fehler = $"Es liess sich kein E-Mail-Programm öffnen. Kopiere den Text. ({e.Message})";
            return;
        }

        try
        {
            _haupt.Dienste.Einstellungen.Setze(Adressschluessel, an);
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Die Adresse ist nicht gespeichert: {e.Message}";
        }
    }

    // Streng, weil sie unverändert in die Adresse kommt: «?» oder «,» fügte weitere Empfänger an.
    private static bool IstAdresse(string text) => text.Split('@') is [{ Length: > 0 } name, { Length: > 0 } ort]
        && ort.Contains('.') && (name + ort).All(z => char.IsAsciiLetterOrDigit(z) || z is '.' or '-' or '_' or '+');

    private static string Englisch(string typ, Modell? modell, string nummer, Firmwarestand? stand, Firma firma) =>
        $"""
        Dear Deye support team,

        I installed the following Deye hybrid inverter and would like to check its firmware.

        Model: {Oder(typ, Geraet(modell, "low voltage battery", "high voltage battery"))}
        Serial number: {Oder(nummer)}
        Firmware MAIN: {Oder(stand?.Main)}
        Firmware HMI: {Oder(stand?.Hmi)}

        1. Which MAIN and HMI versions do you recommend for this serial number?
        2. Is an update necessary, and what does it change?
        3. How is it installed, and who installs it?
        4. Does the backup output switch off during the update, and are the settings kept?

        Please do not start a remote update before I have confirmed a date.

        Kind regards
        {Absender(firma)}
        """.ReplaceLineEndings("\n").TrimEnd();

    private static string Deutsch(string typ, Modell? modell, string nummer, Firmwarestand? stand, Firma firma) =>
        $"""
        Guten Tag

        Ich habe den folgenden Deye-Hybridwechselrichter installiert und möchte seine Firmware prüfen.

        Modell: {Oder(typ, Geraet(modell, "Niedervolt-Batterie", "Hochvolt-Batterie"))}
        Seriennummer: {Oder(nummer)}
        Firmware MAIN: {Oder(stand?.Main)}
        Firmware HMI: {Oder(stand?.Hmi)}

        1. Welche Versionen MAIN und HMI empfehlen Sie für diese Seriennummer?
        2. Ist ein Update nötig, und was ändert es?
        3. Wie wird es installiert, und wer macht das?
        4. Fällt der Notstromausgang während des Updates aus, und bleiben die Einstellungen erhalten?

        Bitte starten Sie kein Update aus der Ferne, bevor ich einen Termin bestätigt habe.

        Freundliche Grüsse
        {Absender(firma)}
        """.ReplaceLineEndings("\n").TrimEnd();

    private static string Geraet(Modell? m, string niedervolt, string hochvolt) => m is null ? ""
        : $"{m.LeistungKw.ToString("0.#", CultureInfo.InvariantCulture)} kW, {(m.Art == Batterieart.Niedervolt ? niedervolt : hochvolt)}";

    private static string Oder(params string?[] texte) => texte.FirstOrDefault(t => !string.IsNullOrEmpty(t)) ?? "___";

    private static string Absender(Firma f) =>
        string.Join("\n", new[] { f.Name.Trim(), f.Telefon.Trim() }.Where(t => t.Length > 0));
}
