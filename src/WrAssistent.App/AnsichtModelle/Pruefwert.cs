using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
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
/// Die Eingabe zu einem <see cref="Pruefziel"/>. Gültiges ist sofort gespeichert, Leeres sofort gelöscht.
/// Solange etwas Ungültiges im Feld steht, gilt der Wert als nicht geprüft.
/// </summary>
public sealed partial class Pruefwert : ObservableObject
{
    public const string NichtAbgelesen = "nicht abgelesen";

    private readonly Func<Pruefziel, string?, string?> _speichere;
    private readonly Action _pruefe;
    private readonly bool _bereit;

    /// <param name="speichere">Bekommt den Wert oder null zum Löschen, liefert eine Fehlermeldung oder null.</param>
    /// <param name="pruefe">Rechnet neu, nachdem gespeichert ist oder ein Fehler im Feld steht.</param>
    public Pruefwert(Pruefziel ziel, Istwert? ist, Func<Pruefziel, string?, string?> speichere, Action pruefe)
    {
        Ziel = ziel;
        _speichere = speichere;
        _pruefe = pruefe;

        // Ausgelesen kann etwas sein, was die Liste nicht kennt. Es bleibt sichtbar.
        Auswahl = ziel.Art != Eingabeart.Auswahl ? []
            : ist is null || ziel.Auswahl.Contains(ist.Wert) ? [NichtAbgelesen, .. ziel.Auswahl]
            : [NichtAbgelesen, .. ziel.Auswahl, ist.Wert];
        Wahl = ist?.Wert ?? NichtAbgelesen;
        Eingabe = ist?.Wert ?? "";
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

    /// <summary>Nennt einen ausgelesenen Wert als solchen, sonst leer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatHerkunft))]
    public partial string Herkunft { get; private set; }

    public bool HatHerkunft => Herkunft.Length > 0;

    partial void OnWahlChanged(string? value)
    {
        // Null setzt nur die Auswahlliste selbst, während sie auf- oder abgebaut wird.
        if (_bereit && value is not null)
        {
            Uebernimm(value == NichtAbgelesen ? null : value, null);
        }
    }

    partial void OnEingabeChanged(string value)
    {
        if (_bereit)
        {
            var (wert, fehler) = Lies(value ?? "");
            Uebernimm(wert, fehler);
        }
    }

    private void Uebernimm(string? wert, string? fehler)
    {
        fehler ??= _speichere(Ziel, wert);
        if (fehler is null)
        {
            Herkunft = "";
        }

        // Erst mit dem Fehler im Feld neu rechnen, sonst zählte noch der alte Wert.
        Fehler = fehler;
        _pruefe();
    }

    private (string? Wert, string? Fehler) Lies(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return (null, null);
        }

        if (Ziel.Art == Eingabeart.Folge)
        {
            var folge = Zahlenfolge().Match(text);
            return folge.Success
                ? ($"{folge.Groups[1].Value}/{folge.Groups[2].Value}", null)
                : (null, "Schreibe zwei Zahlen mit Schrägstrich, zum Beispiel 230/400.");
        }

        if (!Zahleneingabe.Lies(text, out var wert))
        {
            return (null, "Das ist keine gültige Zahl.");
        }

        // «1.000» kann auch tausend heissen. Nur beim Leistungsfaktor schreibt das Gerät es so.
        if (Ziel.Id != "pf" && Math.Abs(wert) == 1 && text.Contains("000", StringComparison.Ordinal))
        {
            return (null, "Das kann 1 oder 1000 heissen. Schreibe es ohne Punkt.");
        }

        var einheit = Einheitszeichen().Match(text).Value;
        if (einheit.Length > 0 && !Passt(einheit))
        {
            return (null, Ziel.Einheit is null ? "Hier gehört nur eine Zahl hin." : $"Hier gehört ein Wert in {Ziel.Einheit} hin.");
        }

        if (Ziel.Art == Eingabeart.Adresse)
        {
            return wert != decimal.Truncate(wert) || wert is < 0 or > 247
                ? (null, "Die Adresse liegt zwischen 00 und 247.")
                : (wert.ToString("00", CultureInfo.InvariantCulture), null);
        }

        // Nur Q1 und Q4 können negativ sein.
        if (wert < 0 && !Ziel.Id.StartsWith("qu.q", StringComparison.Ordinal))
        {
            return (null, "Dieser Wert kann nicht negativ sein.");
        }

        return Ziel.Einheit == "%" && Math.Abs(wert) > 100
            ? (null, "Mehr als 100\u00a0% ist nicht möglich.")
            : (wert.ToString(CultureInfo.InvariantCulture), null);
    }

    // Die Solarleistung heisst am Gerät W, in den Regeln Wp.
    private bool Passt(string einheit) =>
        string.Equals(einheit, Ziel.Einheit, StringComparison.OrdinalIgnoreCase)
        || (Ziel.Einheit == "Wp" && string.Equals(einheit, "W", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"\A([0-9]{2,3})\s*V?\s*/\s*([0-9]{2,3})\s*V?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zahlenfolge();

    [GeneratedRegex(@"[A-Za-z%]+\z")]
    private static partial Regex Einheitszeichen();
}
