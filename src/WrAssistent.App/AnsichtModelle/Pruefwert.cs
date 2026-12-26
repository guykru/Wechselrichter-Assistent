using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

public enum Eingabeart { Zahl, Adresse, Folge, Auswahl }

/// <summary>Ein Feld am Gerät, das man für die Prüfung abliest.</summary>
/// <param name="Ort">Menü und Seite am Gerät.</param>
/// <param name="Auswahl">Mögliche Einstellungen, leer bei freier Eingabe.</param>
/// <param name="SollOffen">Es gibt keinen bestätigten Sollwert, der Wert steht nur im Bericht.</param>
public sealed record Pruefziel(string Id, string Name, string Ort, string? Einheit, Eingabeart Art,
    IReadOnlyList<string> Auswahl, bool SollOffen);

/// <summary>Eine Gruppe von Feldern, die am Gerät auf derselben Seite stehen.</summary>
public sealed record Pruefgruppe(string Titel, string Untertitel, IReadOnlyList<Pruefwert> Felder);

/// <summary>
/// Die Eingabe zu einem <see cref="Pruefziel"/>. Eine Auswahl ist sofort gespeichert, ein getippter Wert erst mit
/// <see cref="Uebernimm"/>. Ungültiges löscht den gespeicherten Wert: Dann gilt er als nicht geprüft.
/// </summary>
public sealed partial class Pruefwert : ObservableObject
{
    public const string NichtAbgelesen = "nicht abgelesen";

    private readonly Func<Pruefziel, string?, string?> _speichere;
    private readonly Action _pruefe;
    private readonly bool _bereit;

    // Der zuletzt übernommene Text. Wurde seither getippt, zählt auch derselbe Text als neue Eingabe.
    private string _uebernommen;
    private bool _getippt;

    /// <param name="hinweis">Was sonst zu diesem Feld gespeichert ist, leer wenn nichts.</param>
    /// <param name="speichere">Bekommt den Wert oder null zum Löschen, liefert eine Fehlermeldung oder null.</param>
    /// <param name="pruefe">Rechnet neu, nachdem sich etwas am Feld geändert hat.</param>
    public Pruefwert(Pruefziel ziel, Istwert? ist, string hinweis, Func<Pruefziel, string?, string?> speichere,
        Action pruefe)
    {
        Ziel = ziel;
        Hinweis = hinweis;
        _speichere = speichere;
        _pruefe = pruefe;

        // Ausgelesen kann etwas sein, was die Liste nicht kennt. Es bleibt sichtbar.
        Auswahl = ziel.Art != Eingabeart.Auswahl ? []
            : ist is null || ziel.Auswahl.Contains(ist.Wert) ? [NichtAbgelesen, .. ziel.Auswahl]
            : [NichtAbgelesen, .. ziel.Auswahl, ist.Wert];
        Wahl = ist?.Wert ?? NichtAbgelesen;
        Eingabe = _uebernommen = ist?.Wert ?? "";
        Herkunft = ist?.Herkunft == Daten.Herkunft.Ausgelesen
            ? $"Vom Gerät gelesen, {ist.Zeit.ToLocalTime().ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture)}"
            : "";
        _bereit = true;
    }

    public Pruefziel Ziel { get; }

    public string Name => Ziel.Name;

    public string Ort => Ziel.Ort;

    // «A» heisst am Gerät schon wie die Einheit.
    private bool NameNenntEinheit => Ziel.Einheit is null || Name.StartsWith($"{Ziel.Einheit} (", StringComparison.Ordinal);

    public string EingabeName => NameNenntEinheit ? Name : $"{Name} in {Ziel.Einheit}";

    public string Beschriftung => NameNenntEinheit ? Name : $"{Name} ({Ziel.Einheit})";

    public string Hinweis { get; }

    public bool HatHinweis => Hinweis.Length > 0;

    public IReadOnlyList<string> Auswahl { get; }

    public bool HatAuswahl => Ziel.Art == Eingabeart.Auswahl;

    /// <summary>Lange Namen brauchen die ganze Breite, kurze stehen neben der Beschriftung.</summary>
    public bool IstBreit => Ziel.Auswahl.Any(a => a.Length > 15);

    [ObservableProperty]
    public partial string Eingabe { get; set; }

    [ObservableProperty]
    public partial string? Wahl { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFehler))]
    public partial string? Fehler { get; private set; }

    public bool HatFehler => Fehler is not null;

    /// <summary>Im Feld steht etwas anderes als in der Datenbank, oder etwas Ungültiges.</summary>
    public bool Unklar => HatFehler || Eingabe != _uebernommen;

    /// <summary>Nennt einen ausgelesenen Wert als solchen, sonst leer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatHerkunft))]
    public partial string Herkunft { get; private set; }

    public bool HatHerkunft => Herkunft.Length > 0;

    /// <summary>Getippt, bevor sich die Eckdaten änderten. Der Wert zählt erst wieder, wenn er bestätigt ist.</summary>
    [ObservableProperty]
    public partial bool Nochmals { get; set; }

    public string StimmtName => $"{Name}, Wert stimmt noch";

    /// <summary>Speichert den getippten Wert. Ohne neue Eingabe geschieht nichts.</summary>
    public void Uebernimm()
    {
        if (!_getippt)
        {
            return;
        }

        var (wert, fehler) = Werteingabe.Lies(Eingabe ?? "", Ziel.Id, Ziel.Einheit, Ziel.Art);
        Speichere(fehler is null ? wert : null, fehler);
    }

    [RelayCommand]
    private void StimmtNoch()
    {
        if (HatAuswahl)
        {
            Speichere(Wahl == NichtAbgelesen ? null : Wahl, null);
        }
        else
        {
            _getippt = true;
            Uebernimm();
        }
    }

    partial void OnWahlChanged(string? value)
    {
        // Null setzt nur die Auswahlliste selbst, während sie auf- oder abgebaut wird.
        if (_bereit && value is not null)
        {
            Speichere(value == NichtAbgelesen ? null : value, null);
        }
    }

    partial void OnEingabeChanged(string value)
    {
        if (!_bereit)
        {
            return;
        }

        _getippt = true;
        var fehler = Werteingabe.Lies(value ?? "", Ziel.Id, Ziel.Einheit, Ziel.Art).Fehler;
        Fehler = fehler;
        _pruefe();
    }

    private void Speichere(string? wert, string? eingabefehler)
    {
        var speicherfehler = _speichere(Ziel, wert);
        if (speicherfehler is null)
        {
            _uebernommen = Eingabe;
            _getippt = false;
            Herkunft = "";
        }

        // Erst mit dem Fehler im Feld neu rechnen, sonst zählte der Wert kurz als geprüft.
        Fehler = string.Join(" ", new[] { eingabefehler, speicherfehler }.OfType<string>()) is { Length: > 0 } text ? text : null;
        _pruefe();
    }
}
