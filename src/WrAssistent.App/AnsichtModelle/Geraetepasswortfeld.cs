using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Zeigt das Gerätepasswort und nimmt es entgegen, in der Einrichtung und unter «Einstellungen». Gelesen wird es erst
/// beim Öffnen.
/// </summary>
/// <param name="knopfText">Steht auf dem Knopf, solange das Feld zu ist.</param>
public sealed partial class Geraetepasswortfeld(HauptModell haupt, string knopfText) : ObservableObject
{
    private Geraetepasswort Ablage => haupt.Dienste.Geraetepasswort;

    public string KnopfText { get; } = knopfText;

    public string Hinweis => Ablage.BleibtErhalten
        ? "Es liegt geschützt auf diesem Laptop. Im Backup und im Protokoll steht es nicht."
        : "Dieser Rechner kann das Passwort nicht aufbewahren. Beim nächsten Start gibst du es nochmals ein.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtWert), nameof(ZeigtEingabe))]
    public partial bool Offen { get; private set; }

    /// <summary>Null, solange das Feld zu ist oder nichts gespeichert ist.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtWert), nameof(ZeigtEingabe), nameof(HatPasswort))]
    public partial string? Gespeichert { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtWert), nameof(ZeigtEingabe))]
    public partial bool Aendert { get; private set; }

    [ObservableProperty]
    public partial string Eingabe { get; set; } = "";

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    public bool HatPasswort => Gespeichert is not null;

    public bool ZeigtWert => Offen && HatPasswort && !Aendert;

    public bool ZeigtEingabe => Offen && !ZeigtWert;

    public string? Ungespeichert => string.IsNullOrWhiteSpace(Eingabe) ? null
        : "Das getippte Gerätepasswort ist noch nicht gespeichert.";

    [RelayCommand]
    private void Oeffnen() => Zeige(offen: true);

    [RelayCommand]
    private void Schliessen() => Zeige(offen: false);

    [RelayCommand]
    private void Aendern() => Aendert = true;

    [RelayCommand]
    private void Abbrechen() => Zeige(offen: true);

    [RelayCommand]
    private void Speichern()
    {
        var passwort = Eingabe.Trim();
        if (passwort.Length == 0)
        {
            Fehler = "Tippe das Passwort ein.";
            return;
        }

        Versuche(() => Ablage.Merke(passwort), "Nicht gespeichert");
    }

    [RelayCommand]
    private void Loeschen() => haupt.Frage("Gerätepasswort löschen?",
        "Die App zeigt es dann nicht mehr. Am Wechselrichter ändert sich nichts.", "Passwort löschen",
        () => Versuche(Ablage.Vergiss, "Nicht gelöscht"));

    private void Versuche(Action aktion, string misslungen)
    {
        try
        {
            aktion();
        }
        catch (Exception e) when (e is CryptographicException || HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"{misslungen}: {e.Message}";
            return;
        }

        Zeige(offen: true);
    }

    private void Zeige(bool offen)
    {
        Eingabe = "";
        Fehler = null;
        Aendert = false;
        Gespeichert = offen ? Ablage.Lies() : null;
        Offen = offen;
    }

    partial void OnEingabeChanged(string value) => Fehler = null;
}
