using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Zeile in der Liste der Anlagen.</summary>
public sealed class Anlagenzeile(HauptModell haupt, Anlage anlage, IReadOnlyList<Schritt> schritte,
    IReadOnlyDictionary<string, Schrittstand> staende, IReadOnlyList<Schritt> betroffen)
{
    public Anlage Anlage { get; } = anlage;

    public string Name => Anlage.Name;

    public string Ort => Anlage.Ort;

    public string Geraet => Anzeige.Geraet(haupt.Dienste.Modul, Anlage.Eckdaten);

    public string Module => Anzeige.Module(haupt.Dienste.Modul, Anlage.Eckdaten);

    public Fortschritt Fortschritt { get; } = new(schritte, staende, betroffen);

    // Einmal beim Laden der Liste, die Anzeige fragt mehrmals.
    private string Pruefung { get; } = anlage.Art == Anlagenart.Bestand ? Pruefstand.Text(haupt.Dienste, anlage) : "";

    public bool ZeigtFortschritt => Anlage.Art == Anlagenart.Neu;

    public string Stand => Auswahl.Fehlt(haupt.Dienste.Modul, Anlage.Eckdaten).Count > 0 ? "Eckdaten fehlen noch"
        : ZeigtFortschritt ? Fortschritt.Text
        : Pruefung;

    public string OeffnenName => $"{Name} öffnen";

    public IRelayCommand Oeffne { get; } = new RelayCommand(() => haupt.OeffneAnlage(anlage.Id));
}
