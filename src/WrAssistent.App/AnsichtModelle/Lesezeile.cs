using CommunityToolkit.Mvvm.ComponentModel;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Uneinheitlich: gleiche Einstellung mehrfach und verschieden. KeinVergleich: gelesen, aber ohne bestätigten Sollwert. NichtDeutbar: Das Gerät liefert etwas, das die App nicht kennt. NichtGelesen: am Display nachschauen.</summary>
public enum Lesezustand { Stimmt, Abweichung, Uneinheitlich, KeinVergleich, NichtDeutbar, NichtGelesen }

/// <summary>Ein ausgelesener Wert neben seinem Sollwert.</summary>
/// <param name="wert">Im Format der Regeln, null wenn es keinen eindeutigen Wert gibt.</param>
public sealed partial class Lesezeile(string sollwertId, string feld, string seite, string? wert, string gelesen, string soll,
    Lesezustand zustand, string hinweis, bool uebernehmen) : ObservableObject
{
    public string SollwertId { get; } = sollwertId;

    public string Feld { get; } = feld;

    /// <summary>Seite im Menü des Geräts. Namen wie «A» oder «Batt» sind erst damit eindeutig.</summary>
    public string Seite { get; } = seite;

    public string? Wert { get; } = wert;

    public string Gelesen { get; } = gelesen;

    public string Soll { get; } = soll;

    public Lesezustand Zustand { get; } = zustand;

    public string Hinweis { get; } = hinweis;

    public bool HatHinweis => Hinweis.Length > 0;

    public bool Waehlbar => Wert is not null;

    public bool WeichtAb => Zustand is Lesezustand.Abweichung or Lesezustand.Uneinheitlich;

    /// <summary>Gelesen, aber ohne eindeutigen Wert. Was dazu gespeichert ist, gilt nicht mehr.</summary>
    public bool Unklar => Zustand is Lesezustand.Uneinheitlich or Lesezustand.NichtDeutbar;

    public string ZustandText => Zustand switch
    {
        Lesezustand.Stimmt => "stimmt",
        Lesezustand.Abweichung => "weicht ab",
        Lesezustand.Uneinheitlich => "ungleich",
        Lesezustand.KeinVergleich => "ohne Vergleich",
        Lesezustand.NichtDeutbar => "nicht deutbar",
        _ => "nicht gelesen",
    };

    public string WahlName => $"{Seite}, {Feld} übernehmen";

    [ObservableProperty]
    public partial bool Uebernehmen { get; set; } = uebernehmen;
}
