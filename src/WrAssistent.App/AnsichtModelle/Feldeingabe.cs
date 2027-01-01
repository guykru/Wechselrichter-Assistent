using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Ein Feld eines Einrichtungsschritts. Normalerweise gilt der Sollwert. Ist er offen, tippt der
/// Installateur den Wert ein. Stellt er etwas anderes ein, braucht es Wert und Begründung.
/// </summary>
public sealed partial class Feldeingabe : ObservableObject
{
    private readonly int _hoechstensA;
    private readonly string? _gespeichert;
    private readonly bool _warAbgelehnt;
    private readonly bool _veraltet;
    private readonly Istwert? _gelesen;
    private readonly Func<string, string, string?>? _hinweis;
    private readonly (bool Abweichend, string Eingabe, string Begruendung) _anfang;

    /// <param name="veraltet">Der Istwert gehört zu früheren Eckdaten.</param>
    /// <param name="vorgabe">Was er bei derselben Kombination zuletzt eingestellt hat.</param>
    /// <param name="hinweis">Bekommt Sollwert-Id und Wert und liefert, was gegen den Wert spricht, oder null.</param>
    public Feldeingabe(Feld feld, Sollwert? soll, Istwert? ist, Entscheidung? entscheidung, int hoechstensA, bool veraltet,
        Vorgabe? vorgabe = null, Func<string, string, string?>? hinweis = null)
    {
        _hinweis = hinweis;
        Id = feld.SollwertId;
        Name = feld.Name;
        Soll = soll;
        _veraltet = veraltet;
        KannAbweichen = soll is { Wert: not null, Status: RegelStatus.Bestaetigt };
        IstOffen = Soll is not null && (Soll.Wert is null || Soll.Status == RegelStatus.Offen);
        _hoechstensA = hoechstensA;
        Vorgabe = IstOffen ? vorgabe : null;
        _gespeichert = ist?.Wert;
        // Was das Gerät ab Werk hat, ist weder ein Sollwert noch ein Vorschlag. Es steht nur daneben.
        _gelesen = IstOffen && ist?.Herkunft == Herkunft.Ausgelesen ? ist : null;
        _warAbgelehnt = entscheidung?.Entscheid == Entscheid.Abgelehnt;

        Abweichend = KannAbweichen && _warAbgelehnt && !IstSollwert(ist?.Wert);
        // Ohne Sollwert fiele ein alter Wert nicht auf, und ein Klick würde ihn für die neuen Eckdaten bestätigen.
        Eingabe = (IstOffen && !veraltet && _gelesen is null) || Abweichend ? ist?.Wert ?? "" : "";
        Begruendung = Abweichend ? entscheidung!.Begruendung : "";
        _anfang = (Abweichend, Eingabe, Begruendung);
    }

    public string Id { get; }

    /// <summary>Der Name am Gerät.</summary>
    public string Name { get; }

    /// <summary>Null, wenn die Regeln dieses Feld nicht kennen.</summary>
    public Sollwert? Soll { get; }

    /// <summary>Ohne bestätigten Sollwert. Dann steht das Eingabefeld gleich da.</summary>
    public bool IstOffen { get; }

    public bool KannAbweichen { get; }

    public string Einheit => Soll?.Einheit ?? "";

    public string Beschriftung => Einheit.Length == 0 ? Name : $"{Name}, in {Einheit}";

    /// <summary>Ein Vorschlag aus einer früheren Anlage. Eingetragen wird er nur auf Knopfdruck.</summary>
    public Vorgabe? Vorgabe { get; }

    public string? VorgabeText => Vorgabe is null ? null : Vorgabewerte.Text(Vorgabe, Soll!.Einheit);

    public string VorgabeName => $"{Name}, {VorgabeText}, übernehmen";

    /// <summary>Steht der Wert schon im Feld, braucht es den Vorschlag nicht mehr.</summary>
    public bool ZeigtVorgabe => Vorgabe is not null
        && !(Getippt.Wert is { } wert && Werteingabe.Gleich(Vorgabe.Wert, wert));

    /// <summary>Was zuletzt vom Gerät gelesen wurde. Eingetragen wird es nur auf Knopfdruck.</summary>
    public string? GelesenText => _gelesen is null ? null
        : $"Am Gerät steht {Anzeige.Feldwert(Name, _gelesen.Wert, Soll!.Einheit)}, gelesen am "
            + _gelesen.Zeit.ToLocalTime().ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public string GelesenName => $"{Name}, {GelesenText}, übernehmen";

    public bool ZeigtGelesen => _gelesen is not null
        && !(Getippt.Wert is { } wert && Werteingabe.Gleich(_gelesen.Wert, wert));

    /// <summary>Was die Anleitung zu einem offenen Wert schon sagt.</summary>
    public string? OffenerHinweis => !IstOffen ? null
        : Id is "qu.q1" or "qu.q4" ? "Vorgabe des Netzbetreibers. Mit dem cos φ bei der Anlage rechnet die App den Wert."
        : Soll!.Wert is { } wert ? $"Noch nicht bestätigt: {Anzeige.Feldwert(Name, wert, Soll.Einheit)}"
        : null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Anzeigewert), nameof(Groesse), nameof(Zusatz), nameof(ZeigtAbweichen), nameof(Hinweis))]
    public partial bool Abweichend { get; private set; }

    public bool ZeigtAbweichen => KannAbweichen && !Abweichend;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Anzeigewert), nameof(Groesse), nameof(ZeigtOffen), nameof(ZeigtVorgabe), nameof(ZeigtGelesen),
        nameof(Hinweis))]
    public partial string Eingabe { get; set; }

    /// <summary>Was gegen den getippten Wert spricht. Bestätigen lässt er sich trotzdem.</summary>
    public string? Hinweis =>
        (IstOffen || Abweichend) && Getippt.Wert is { } wert ? _hinweis?.Invoke(Id, wert) : null;

    [ObservableProperty]
    public partial string Begruendung { get; set; }

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    [ObservableProperty]
    public partial string? BegruendungFehler { get; private set; }

    /// <summary>Der grosse Wert: was eingetippt oder gespeichert ist, sonst der Sollwert.</summary>
    public string Anzeigewert =>
        Soll is null ? "laut Beschreibung"
        : (IstOffen || Abweichend) && Getippt.Wert is { } getippt ? Anzeige.Feldwert(Name, getippt, Soll.Einheit)
        : IstOffen ? "offen"
        : Anzeige.Feldwert(Name, Soll.Wert!, Soll.Einheit);

    /// <summary>Lange Werte kleiner, damit sie auf eine Zeile passen.</summary>
    public double Groesse => Anzeigewert.Length > 16 ? 25 : Anzeigewert.Length > 10 ? 30 : 42;

    public bool ZeigtOffen => IstOffen && Getippt.Wert is null;

    public string? Zusatz =>
        IstOffen ? _veraltet && _gelesen is null ? ZuletztGespeichert : null
        : Soll?.Wert is not { } soll ? null
        : Abweichend ? $"Sollwert {Anzeige.Feldwert(Name, soll, Soll.Einheit)}"
        : !IstSollwert(_gespeichert) ? ZuletztGespeichert
        : null;

    private string? ZuletztGespeichert => _gespeichert is null ? null
        : $"Zuletzt gespeichert: {Anzeige.Feldwert(Name, _gespeichert, Soll?.Einheit)}";

    /// <summary>Steht hier etwas anderes als in der Datenbank?</summary>
    public bool HatUngespeichertes =>
        _anfang.Abweichend != Abweichend
            ? _anfang.Abweichend || !string.IsNullOrWhiteSpace(Eingabe + Begruendung)
            : (IstOffen || Abweichend) && (_anfang.Eingabe, _anfang.Begruendung) != (Eingabe, Begruendung);

    /// <summary>Was zu speichern ist, null ohne Wert. Vorher <see cref="Pruefe"/> aufrufen.</summary>
    public string? Istwert =>
        Soll is null ? null
        : IstOffen || WeichtAb ? Getippt.Wert
        : Soll.Wert;

    /// <summary>Eine Ablehnung, oder was eine frühere Ablehnung ablöst. Null, wenn nichts zu entscheiden war.</summary>
    public (Entscheid Entscheid, string Begruendung)? Entscheidung =>
        WeichtAb ? (Entscheid.Abgelehnt, Begruendung.Trim())
        : !_warAbgelehnt ? null
        : (IstOffen ? Entscheid.Offen : Entscheid.Angenommen, "");

    private (string? Wert, string? Fehler) Getippt =>
        Soll is null ? (null, null) : Werteingabe.Pruefe(Eingabe, Soll, _hoechstensA);

    // Wer als anderen Wert den Sollwert eintippt, weicht nicht ab.
    private bool WeichtAb => Abweichend && !IstSollwert(Getippt.Wert);

    /// <summary>Lässt sich das Feld so bestätigen? Setzt sonst die Meldungen.</summary>
    public bool Pruefe()
    {
        Fehler = null;
        BegruendungFehler = null;
        if (!IstOffen && !Abweichend)
        {
            return true;
        }

        var (wert, fehler) = Getippt;
        Fehler = fehler ?? (wert is not null ? null
            : IstOffen ? "Trage ein, was am Gerät steht. Weisst du es noch nicht, wähle «Später»."
            : "Trage den Wert ein, den du eingestellt hast.");
        if (WeichtAb && string.IsNullOrWhiteSpace(Begruendung))
        {
            BegruendungFehler = "Schreib kurz, warum. Die Begründung steht im Protokoll.";
        }

        return Fehler is null && BegruendungFehler is null;
    }

    [RelayCommand]
    private void UebernimmVorgabe() => Eingabe = Vorgabe?.Wert ?? Eingabe;

    [RelayCommand]
    private void UebernimmGelesen() => Eingabe = _gelesen?.Wert ?? Eingabe;

    [RelayCommand]
    private void WeicheAb() => Abweichend = true;

    [RelayCommand]
    private void NimmSollwert()
    {
        Abweichend = false;
        Eingabe = "";
        Begruendung = "";
        Fehler = null;
        BegruendungFehler = null;
    }

    partial void OnEingabeChanged(string value) => Fehler = Getippt.Fehler;

    partial void OnBegruendungChanged(string value) => BegruendungFehler = null;

    private bool IstSollwert(string? wert) =>
        wert is not null && Soll?.Wert is { } soll && Werteingabe.Gleich(soll, wert);
}
