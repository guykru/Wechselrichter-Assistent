using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Die Startseite: die laufende Einrichtung und alle Anlagen.</summary>
public sealed partial class StartModell(HauptModell haupt) : ObservableObject
{
    public IReadOnlyList<Anlagenzeile> Anlagen { get; } = haupt.Anlagen;

    public bool HatAnlagen => Anlagen.Count > 0;

    public bool IstLeer => !HatAnlagen;

    /// <summary>Die Einrichtung, die zuletzt lief. Angefangene kommen vor neuen.</summary>
    public Anlagenzeile? Laufende { get; } = haupt.Anlagen
        .Where(z => z.ZeigtFortschritt && z.Fortschritt.Aktuell is not null)
        .OrderByDescending(z => z.Fortschritt.Erledigt > 0)
        .ThenByDescending(z => z.Anlage.Geaendert)
        .FirstOrDefault();

    public bool HatLaufende => Laufende is not null;

    public string LaufendeZeile => Laufende is { } l
        ? $"{l.Name}, Schritt {l.Fortschritt.Aktuell!.Nr} von {l.Fortschritt.Anzahl}"
        : "";

    public string LaufenderSchritt => Laufende?.Fortschritt.Aktuell?.Titel ?? "";

    // Ohne Solarleistung fehlt der Einrichtung noch etwas. Dann führt der Knopf zu den Eckdaten.
    private bool KannFortsetzen => haupt.IstAngemeldet(ReiterId.Einrichtung) && Laufende?.Anlage.Eckdaten.Wp > 0;

    public string FortsetzenText => !KannFortsetzen ? "Anlage öffnen"
        : Laufende!.Fortschritt.Erledigt == 0 ? "Einrichtung starten"
        : "Einrichtung fortsetzen";

    [RelayCommand]
    private void Fortsetzen()
    {
        if (Laufende is { } l)
        {
            haupt.OeffneAnlage(l.Anlage.Id, KannFortsetzen ? ReiterId.Einrichtung : ReiterId.Anlage);
        }
    }

    /// <summary>Stand des Backups. Darin steht auch, ob es schon eingerichtet ist.</summary>
    public Backupdienst Backup { get; } = haupt.Backup;

    [RelayCommand]
    private void ZumBackup() => haupt.OeffneBereich(BereichId.Backup);

    [RelayCommand]
    private void NeueAnlage() => haupt.NeueAnlage();

    [RelayCommand]
    private void BestehendePruefen() => haupt.BestehendePruefen();
}
