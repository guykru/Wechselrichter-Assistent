using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Wonach sich die Liste filtern lässt.</summary>
public enum Anlagenstand { InArbeit, PruefungOffen, Fertig }

/// <summary>Eine Anlage mit Kunde und Fortschritt, für Startseite und Kundenseite.</summary>
public sealed class Anlagenzeile(HauptModell haupt, Anlage anlage, Kunde? kunde, IReadOnlyList<Schritt> schritte,
    IReadOnlyDictionary<string, Schrittstand> staende, IReadOnlyList<Schritt> betroffen)
{
    public Anlage Anlage { get; } = anlage;

    /// <summary>Null, solange die Anlage niemandem zugeordnet ist.</summary>
    public Kunde? Kunde { get; } = kunde;

    public string Name => Anlage.Name;

    public string Ort => Anlage.Ort;

    public string Geraet => Anzeige.Geraet(haupt.Dienste.Modul, Anlage.Eckdaten);

    public string Module => Anzeige.Module(haupt.Dienste.Modul, Anlage.Eckdaten);

    public string Beschreibung => string.Join(", ", new[] { Ort, Geraet, Module }.Where(t => t.Length > 0));

    public Fortschritt Fortschritt { get; } = new(schritte, staende, betroffen);

    // Einmal beim Laden der Liste, die Anzeige fragt mehrmals.
    private string Pruefung { get; } = anlage.Art == Anlagenart.Bestand ? Pruefstand.Text(haupt.Dienste, anlage) : "";

    public bool ZeigtFortschritt => Anlage.Art == Anlagenart.Neu;

    public string Stand => Auswahl.Fehlt(haupt.Dienste.Modul, Anlage.Eckdaten).Count > 0 ? "Eckdaten fehlen noch"
        : ZeigtFortschritt ? Fortschritt.Text
        : Pruefung;

    public Anlagenstand Einordnung =>
        ZeigtFortschritt ? Fortschritt.Fertig ? Anlagenstand.Fertig : Anlagenstand.InArbeit
        : Pruefung.StartsWith(Pruefstand.Geprueft, StringComparison.Ordinal) ? Anlagenstand.Fertig
        : Anlagenstand.PruefungOffen;

    /// <summary>Ohne Solarleistung fehlt der Einrichtung noch etwas. Dann führt der Knopf zu den Eckdaten.</summary>
    public bool KannEinrichten => ZeigtFortschritt && haupt.IstAngemeldet(ReiterId.Einrichtung)
        && Anlage.Eckdaten.Wp > 0 && Fortschritt.Anzahl > 0;

    private bool IstOffen => Einordnung != Anlagenstand.Fertig;

    private bool KannPruefen => !ZeigtFortschritt && haupt.IstAngemeldet(ReiterId.Pruefung) && Fortschritt.Anzahl > 0;

    private string Ziel => !IstOffen ? ReiterId.Anlage
        : KannEinrichten ? ReiterId.Einrichtung
        : KannPruefen ? ReiterId.Pruefung
        : ReiterId.Anlage;

    public string WeiterText => Ziel switch
    {
        ReiterId.Einrichtung => Fortschritt.Begonnen ? "Fortsetzen" : "Starten",
        ReiterId.Pruefung => "Zur Prüfung",
        _ => "Öffnen",
    };

    public string OeffnenName => $"{Name} öffnen";

    public string WeiterName => $"{WeiterText}, {Name}";

    public IRelayCommand Oeffne { get; } = new RelayCommand(() => haupt.OeffneAnlage(anlage.Id));

    public IRelayCommand WeiterCommand => field ??= new RelayCommand(() => haupt.OeffneAnlage(Anlage.Id, Ziel));
}
