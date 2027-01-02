using CommunityToolkit.Mvvm.ComponentModel;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Was in einer Zeile der Tabelle steht. <paramref name="Offen"/> ist gesetzt, wenn man den Wert eintippen kann.</summary>
public sealed record Sollwertinhalt(string Feld, string Wert, string Rechnung, string Quelle, Sollwert? Offen);

/// <summary>Eine Zeile der Sollwerttabelle, bei offenen Werten mit Eingabe.</summary>
public sealed partial class SollwertZeile : ObservableObject
{
    private readonly Func<string, string?, string?> _speichere;
    private readonly Func<string, string, string?>? _hinweis;
    private readonly bool _bereit;

    // Der zuletzt gespeicherte Wert, oder null.
    private string? _gespeichert;

    // Der zuletzt übernommene Text.
    private string _uebernommen;

    /// <param name="alt">Der Istwert ist für andere Eckdaten getippt. Dann steht er nur daneben.</param>
    /// <param name="hinweis">Bekommt Sollwert-Id und Zahl und liefert, was gegen den Wert spricht, oder null.</param>
    /// <param name="speichere">Bekommt Sollwert-Id und Zahl, null zum Löschen, und liefert eine Fehlermeldung oder null.</param>
    public SollwertZeile(Sollwertinhalt inhalt, Istwert? ist, int hoechstensA, bool alt, Func<string, string?, string?> speichere,
        Func<string, string, string?>? hinweis = null)
    {
        _hinweis = hinweis;
        Inhalt = inhalt;
        HoechstensA = hoechstensA;
        _speichere = speichere;
        // Was das Gerät ab Werk hat, ist kein eingestellter Wert. Auch das steht nur daneben.
        IstGelesen = ist?.Herkunft == Herkunft.Ausgelesen;
        IstAlt = alt && ist is not null && !IstGelesen;
        AlterWert = IstGelesen
            ? $"Am Gerät steht {Anzeige.Wert(ist!.Wert, Einheit.Length > 0 ? Einheit : null)}. Tippe ein, was du einstellst."
            : IstAlt ? $"Mit anderen Eckdaten gespeichert: {Anzeige.Wert(ist!.Wert, Einheit.Length > 0 ? Einheit : null)}. Prüfe ihn und tippe ihn neu ein."
            : "";
        ist = IstAlt || IstGelesen ? null : ist;
        _gespeichert = ist?.Wert;
        Eingabe = _uebernommen = ist?.Wert ?? "";
        Zustand = ist is null ? "" : $"Gespeichert am {ist.Zeit.ToLocalTime():dd.MM.yyyy, HH:mm}";
        _bereit = true;
    }

    public Sollwertinhalt Inhalt { get; }

    public int HoechstensA { get; }

    public string Feld => Inhalt.Feld;

    public string Wert => Inhalt.Wert;

    public string Rechnung => Inhalt.Rechnung;

    public string Quelle => Inhalt.Quelle;

    public bool HatQuelle => Quelle.Length > 0;

    public bool IstOffen => Inhalt.Offen is not null;

    public string Einheit => Inhalt.Offen?.Einheit ?? "";

    public string EingabeName => $"{Feld}, eingestellter Wert" + (Einheit.Length > 0 ? $" in {Einheit}" : "");

    /// <summary>Was für andere Eckdaten gespeichert oder vom Gerät gelesen ist, leer wenn nichts.</summary>
    public string AlterWert { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAlterWert))]
    public partial bool IstAlt { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAlterWert))]
    public partial bool IstGelesen { get; private set; }

    public bool ZeigtAlterWert => IstAlt || IstGelesen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Hinweis), nameof(HatHinweis))]
    public partial string Eingabe { get; set; }

    /// <summary>Was gegen den getippten Wert spricht. Speichern lässt er sich trotzdem.</summary>
    public string? Hinweis => Inhalt.Offen is { } offen
        && Werteingabe.Pruefe(Eingabe ?? "", offen, HoechstensA).Wert is { } wert ? _hinweis?.Invoke(offen.Id, wert) : null;

    public bool HatHinweis => Hinweis is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFehler))]
    public partial string? Fehler { get; private set; }

    public bool HatFehler => Fehler is not null;

    /// <summary>Ob und wann der Wert gespeichert wurde.</summary>
    [ObservableProperty]
    public partial string Zustand { get; private set; }

    /// <summary>Getippt, aber noch nicht übernommen.</summary>
    public bool IstGetippt => Eingabe != _uebernommen;

    partial void OnEingabeChanged(string value)
    {
        if (_bereit && Inhalt.Offen is { } offen)
        {
            Fehler = Pruefe(value ?? "", offen).Fehler;
            Zustand = "";
        }
    }

    /// <summary>Speichert den getippten Wert, ein leeres Feld löscht ihn. Ist er ungültig, bleibt der bisherige.</summary>
    public void Uebernimm()
    {
        if (!IstGetippt || Inhalt.Offen is not { } offen)
        {
            return;
        }

        var (zahl, fehler) = Pruefe(Eingabe ?? "", offen);
        if (fehler is null)
        {
            _uebernommen = Eingabe ?? "";
        }

        var geloescht = false;
        if (fehler is null && zahl != _gespeichert)
        {
            fehler = _speichere(offen.Id, zahl);
            if (fehler is null)
            {
                _gespeichert = zahl;
                geloescht = zahl is null;
                IstAlt = IstGelesen = false;
            }
            else
            {
                // Bleibt offen, der nächste Versuch speichert nochmals.
                _uebernommen = _gespeichert ?? "";
            }
        }

        Fehler = fehler;
        Zustand = fehler is null && zahl is not null ? "Gespeichert" : geloescht ? "Wert gelöscht" : "";
    }

    private (string? Zahl, string? Fehler) Pruefe(string text, Sollwert offen)
    {
        var bleibt = _gespeichert is null ? "" : $" Gespeichert bleibt {Anzeige.Wert(_gespeichert, offen.Einheit)}.";
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        var (zahl, fehler) = Werteingabe.Pruefe(text, offen, HoechstensA);
        return (zahl, fehler is null ? null : fehler + bleibt);
    }
}
