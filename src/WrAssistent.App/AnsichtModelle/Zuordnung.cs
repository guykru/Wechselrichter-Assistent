using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Das aufklappbare Feld, das eine Anlage einem Kunden gibt.</summary>
public sealed partial class Zuordnung(HauptModell haupt, Anlagenzeile zeile) : ObservableObject
{
    public string Frage => $"Zu welchem Kunden gehört «{zeile.Name}»?";

    public IReadOnlyList<Kunde> Kunden { get; } = [.. haupt.Kunden.Where(k => k.Id != zeile.Kunde?.Id)];

    public bool HatKunden => Kunden.Count > 0;

    [ObservableProperty]
    public partial bool IstOffen { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ZuordnenCommand))]
    public partial Kunde? Kunde { get; set; }

    public string KnopfName => $"Kunde für {zeile.Name} wählen";

    [RelayCommand]
    private void Umschalten() => IstOffen = !IstOffen;

    private bool IstGewaehlt => Kunde is not null;

    [RelayCommand(CanExecute = nameof(IstGewaehlt))]
    private void Zuordnen()
    {
        if (Kunde is { } kunde)
        {
            haupt.OrdneZu(zeile.Anlage, kunde);
        }
    }

    /// <summary>Oft heisst die Anlage schon wie der Kunde. Auf seiner Seite lässt sich das gleich ändern.</summary>
    [RelayCommand]
    private void NeuerKunde() => haupt.OrdneZu(zeile.Anlage,
        new Kunde(Guid.NewGuid(), zeile.Name, zeile.Ort, "", "", ""), istNeu: true);
}
