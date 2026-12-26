using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Vorschlag der Prüfung mit dem Entscheid dazu.</summary>
public sealed partial class Vorschlagskarte : ObservableObject
{
    private readonly Func<Vorschlagskarte, Entscheid, string, string?> _entscheide;
    private readonly Action<Vorschlagskarte> _klappe;
    private string _gespeicherteBegruendung = "";

    /// <param name="entscheide">Speichert den Entscheid, liefert eine Fehlermeldung oder null.</param>
    /// <param name="klappe">Der Kopf wurde angeklickt.</param>
    public Vorschlagskarte(Vorschlag vorschlag, string feld, string? einheit,
        Func<Vorschlagskarte, Entscheid, string, string?> entscheide, Action<Vorschlagskarte> klappe)
    {
        Vorschlag = vorschlag;
        Feld = feld;
        Ist = Anzeige.Wert(vorschlag.Ist, einheit);
        Soll = Anzeige.Wert(vorschlag.Soll, einheit);
        _entscheide = entscheide;
        _klappe = klappe;
    }

    public Vorschlag Vorschlag { get; }

    public string Feld { get; }

    public string Ist { get; }

    public string Soll { get; }

    public string Stufe => Vorschlag.Stufe switch
    {
        Kern.Stufe.Sicherheit => "Sicherheit",
        Kern.Stufe.Fehler => "Fehler",
        _ => "Optimierung",
    };

    public bool IstSicherheit => Vorschlag.Stufe == Kern.Stufe.Sicherheit;

    public bool IstFehler => Vorschlag.Stufe == Kern.Stufe.Fehler;

    public bool IstOptimierung => Vorschlag.Stufe == Kern.Stufe.Optimierung;

    public string AmDisplay => Vorschlag.Menuepfad.Replace(" > ", " › ", StringComparison.Ordinal);

    public string KopfName => $"{Stufe}, {Feld}, {Ist} statt {Soll}, {StandText}";

    [ObservableProperty]
    public partial bool Aufgeklappt { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StandText), nameof(KopfName), nameof(IstAngenommen), nameof(AnnehmenText),
        nameof(AblehnenText))]
    public partial Entscheid Entscheid { get; private set; }

    /// <summary>Das Feld für die Begründung ist offen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AblehnenText), nameof(Ungespeichert))]
    public partial bool FragtNachGrund { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ungespeichert), nameof(AblehnenText))]
    public partial string Begruendung { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFehler))]
    public partial string? Fehler { get; private set; }

    public bool HatFehler => Fehler is not null;

    public string StandText => Entscheid.ToString();

    public bool IstAngenommen => Entscheid == Entscheid.Angenommen;

    public string AnnehmenText => IstAngenommen ? "Angenommen" : "Vorschlag annehmen";

    public string AblehnenText => !FragtNachGrund ? "Ablehnen"
        : Entscheid != Entscheid.Abgelehnt ? "Ablehnung speichern"
        : Ungespeichert ? "Begründung speichern"
        : "Abgelehnt";

    /// <summary>Eine Begründung ist getippt, aber noch nicht gespeichert.</summary>
    public bool Ungespeichert => FragtNachGrund && Begruendung.Trim() != _gespeicherteBegruendung;

    /// <summary>Zeigt den gespeicherten Entscheid.</summary>
    internal void Zeige(Entscheidung? entscheidung)
    {
        _gespeicherteBegruendung = entscheidung?.Entscheid == Entscheid.Abgelehnt ? entscheidung.Begruendung : "";
        Entscheid = entscheidung?.Entscheid ?? Entscheid.Offen;
        if (Entscheid == Entscheid.Abgelehnt)
        {
            Begruendung = _gespeicherteBegruendung;
            FragtNachGrund = true;
        }

        OnPropertyChanged(nameof(Ungespeichert));
        OnPropertyChanged(nameof(AblehnenText));
    }

    [RelayCommand]
    private void Klappe() => _klappe(this);

    [RelayCommand]
    private void Annehmen()
    {
        if (!IstAngenommen && Entscheide(Entscheid.Angenommen, ""))
        {
            FragtNachGrund = false;
        }
    }

    [RelayCommand]
    private void Ablehnen()
    {
        if (!FragtNachGrund)
        {
            FragtNachGrund = true;
        }
        else if (string.IsNullOrWhiteSpace(Begruendung))
        {
            Fehler = "Ohne Begründung lässt sich der Vorschlag nicht ablehnen.";
        }
        else if (Entscheid != Entscheid.Abgelehnt || Ungespeichert)
        {
            Entscheide(Entscheid.Abgelehnt, Begruendung.Trim());
        }
    }

    partial void OnBegruendungChanged(string value) => Fehler = null;

    private bool Entscheide(Entscheid entscheid, string begruendung)
    {
        Fehler = _entscheide(this, entscheid, begruendung);
        return Fehler is null;
    }
}
