using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine offene Erinnerung, auf der Kundenseite oder auf der Startseite.</summary>
/// <param name="Kunde">Name des Kunden, auf der Startseite gezeigt.</param>
/// <param name="IstFaellig">Der Tag ist heute oder schon vorbei.</param>
public sealed record Erinnerungszeile(Erinnerung Erinnerung, string Kunde, bool IstFaellig)
{
    public string Datum => Erinnerung.Faellig.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public string Text => Erinnerung.Text;

    public required IRelayCommand Erledige { get; init; }

    public IRelayCommand? Loesche { get; init; }

    public IRelayCommand? OeffneKunde { get; init; }

    /// <summary>Hinter dem Datum, wenn der Tag da ist.</summary>
    public string FaelligText => IstFaellig ? ", fällig" : "";

    public string ErledigeName => $"Erinnerung vom {Datum} erledigt";

    public string LoescheName => $"Erinnerung vom {Datum} löschen";

    public string OeffneName => $"{Kunde} öffnen";

    /// <summary>Heute oder früher, nach der Uhr der App.</summary>
    public static bool Faellig(Erinnerung e, Dienste dienste) =>
        e.Faellig <= DateOnly.FromDateTime(dienste.Jetzt.Date);
}

/// <summary>Die offenen Erinnerungen eines Kunden und das Feld für eine neue.</summary>
/// <param name="geaendert">Nach dem Erledigen oder Löschen, damit die Seite ihren Verlauf neu liest.</param>
public sealed partial class Erinnerungsliste(HauptModell haupt, Guid kundeId, Action geaendert) : ObservableObject
{
    private static readonly string[] Formate = ["d.M.yyyy", "d.M.yy"];

    private readonly Dienste _dienste = haupt.Dienste;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatOffene))]
    public partial IReadOnlyList<Erinnerungszeile> Offene { get; private set; } = [];

    public bool HatOffene => Offene.Count > 0;

    [ObservableProperty]
    public partial string Datum { get; set; } = "";

    [ObservableProperty]
    public partial string Text { get; set; } = "";

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    /// <summary>Ein Text steht im Feld und ist noch nicht gemerkt.</summary>
    public bool HatEingabe => !string.IsNullOrWhiteSpace(Text);

    /// <summary>Liest die offenen neu. Ein Lesefehler lässt die Liste, wie sie ist.</summary>
    public void Lies() => Offene =
    [
        .. _dienste.Erinnerungen.Kunde(kundeId).Where(e => e.Erledigt is null).Select(e =>
            new Erinnerungszeile(e, "", Erinnerungszeile.Faellig(e, _dienste))
            {
                Erledige = new RelayCommand(() => Speichere(() => _dienste.Erinnerungen.Erledige(e.Id, _dienste.Jetzt))),
                Loesche = new RelayCommand(() => haupt.Frage("Erinnerung löschen?",
                    $"«{e.Text}» lässt sich danach nicht zurückholen.", "Erinnerung löschen",
                    () => Speichere(() => _dienste.Erinnerungen.Loesche(e.Id)))),
            }),
    ];

    [RelayCommand]
    private void InEinemMonat() => Setze(_dienste.Jetzt.Date.AddMonths(1));

    [RelayCommand]
    private void InEinemJahr() => Setze(_dienste.Jetzt.Date.AddYears(1));

    [RelayCommand]
    private void Merke()
    {
        if (!DateOnly.TryParseExact(Datum.Trim(), Formate, CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var tag))
        {
            Fehler = "Schreibe den Tag so: 26.12.2026.";
            return;
        }

        if (tag < DateOnly.FromDateTime(_dienste.Jetzt.Date))
        {
            Fehler = "Dieser Tag ist schon vorbei.";
            return;
        }

        if (!HatEingabe)
        {
            Fehler = "Schreibe kurz, woran du denken willst.";
            return;
        }

        var text = Text;
        if (Speichere(() => _dienste.Erinnerungen.Merke(kundeId, tag, text)))
        {
            Datum = "";
            Text = "";
        }
    }

    private void Setze(DateTime tag)
    {
        Datum = tag.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        Fehler = null;
    }

    private bool Speichere(Action arbeit)
    {
        try
        {
            arbeit();
            Fehler = null;
            Lies();
            geaendert();
            return true;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Nicht gespeichert: {e.Message}";
            return false;
        }
    }
}
