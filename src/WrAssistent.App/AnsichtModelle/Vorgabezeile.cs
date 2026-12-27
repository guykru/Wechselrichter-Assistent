using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Ein eigener Standardwert unter «Einstellungen». Beim Ändern gelten dieselben Grenzen wie in der Einrichtung. Er
/// bleibt ein Vorschlag, die Regeln sind davon nicht betroffen.
/// </summary>
public sealed partial class Vorgabezeile : ObservableObject
{
    private readonly Vorgabe _vorgabe;
    private readonly Sollwert? _soll;
    private readonly int _hoechstensA;
    private readonly Func<Vorgabe, string?> _speichere;
    private readonly Action<Vorgabe> _loesche;

    /// <param name="speichere">Liefert null oder warum es nicht ging.</param>
    public Vorgabezeile(IHerstellerModul modul, Vorgabe vorgabe, Func<Vorgabe, string?> speichere, Action<Vorgabe> loesche)
    {
        _vorgabe = vorgabe;
        _speichere = speichere;
        _loesche = loesche;
        (Titel, Text) = Vorgabewerte.Beschreibe(modul, vorgabe);
        var eckdaten = Vorgabewerte.Eckdaten(vorgabe);
        _soll = Auswahl.Berechne(modul, eckdaten).Werte.FirstOrDefault(w => w.Id == vorgabe.SollwertId);
        _hoechstensA = modul.Modelle.FirstOrDefault(m => m.Id == vorgabe.ModellId)?.GeraeteMaxA ?? 0;
        Hinweis = KannAendern ? null
            : _soll is null ? "Diese Kombination kennt die App nicht mehr. Den Wert schlägt sie nicht mehr vor."
            : "Hier gilt heute der Sollwert aus den Regeln. Diesen Wert schlägt die App nicht mehr vor.";
        Eingabe = vorgabe.Wert;
    }

    public string Titel { get; }

    public string Text { get; }

    public string? Hinweis { get; }

    /// <summary>Nur solange die Regeln den Wert offen lassen. Sonst wäre die Änderung wirkungslos.</summary>
    public bool KannAendern => Vorgabewerte.Passt(_soll);

    public string Einheit => _soll?.Einheit is { } e ? $"Neuer Wert, in {e}" : "Neuer Wert";

    public string AendernName => $"{Titel} ändern, {Text}";

    public string LoeschName => $"{Titel} löschen, {Text}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAendern))]
    public partial bool Bearbeitet { get; private set; }

    public bool ZeigtAendern => KannAendern && !Bearbeitet;

    [ObservableProperty]
    public partial string Eingabe { get; set; }

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    public string? Ungespeichert => Bearbeitet && Eingabe.Trim() != _vorgabe.Wert
        ? $"Die Änderung bei «{Titel}» ist noch nicht gespeichert." : null;

    /// <summary>Dieselbe Kombination und derselbe Sollwert, mit irgendeinem Wert.</summary>
    public bool Gehoert(Vorgabe v) => v with { Wert = _vorgabe.Wert, Zeit = _vorgabe.Zeit } == _vorgabe;

    partial void OnEingabeChanged(string value) => Fehler = null;

    [RelayCommand]
    private void Aendern() => Bearbeitet = KannAendern;

    [RelayCommand]
    private void Abbrechen()
    {
        Eingabe = _vorgabe.Wert;
        Bearbeitet = false;
    }

    [RelayCommand]
    private void Speichern()
    {
        if (!KannAendern)
        {
            return;
        }

        var (wert, fehler) = Werteingabe.Pruefe(Eingabe, _soll!, _hoechstensA);
        Fehler = fehler ?? (wert is null ? "Trage einen Wert ein, oder lösche den Eintrag."
            : Werteingabe.Gleich(wert, _vorgabe.Wert) ? null
            : _speichere(_vorgabe with { Wert = wert }));
        if (Fehler is null)
        {
            Abbrechen();
        }
    }

    [RelayCommand]
    private void Loeschen() => _loesche(_vorgabe);
}
