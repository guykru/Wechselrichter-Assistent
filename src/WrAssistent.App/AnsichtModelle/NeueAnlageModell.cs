using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Eintrag der Kundenauswahl. Ohne Id ist es «Neuer Kunde».</summary>
/// <param name="Zusatz">Unterscheidet gleiche Namen.</param>
public sealed record Kundenwahl(Guid? Id, string Name, string Zusatz = "");

/// <summary>Womit eine neue Anlage beginnt: leer oder mit den Eckdaten einer anderen.</summary>
public sealed partial class Vorlage(Anlagenzeile? anlage, Action<Vorlage> gewaehlt) : ObservableObject
{
    public Anlagenzeile? Anlage { get; } = anlage;

    public string Titel => Anlage is null ? "Leer beginnen" : $"Wie «{Anlage.Name}»";

    public string Text => Anlage is null ? "Alles selbst eintragen"
        : string.Join(", ", new[] { Anlage.Kunde?.Name, Anlage.Geraet, Anlage.Module }.Where(t => !string.IsNullOrEmpty(t)));

    public string Name => $"{Titel}, {Text}";

    [ObservableProperty]
    public partial bool Gewaehlt { get; set; }

    partial void OnGewaehltChanged(bool value)
    {
        if (value)
        {
            gewaehlt(this);
        }
    }
}

/// <summary>Eine Zeile unter «Das kommt von …».</summary>
public sealed record Uebernahme(string Name, string Wert, bool Pruefen = false)
{
    public string PruefenText => Pruefen ? ", bitte prüfen" : "";
}

/// <summary>
/// «Neue Anlage» und «Bestehende Anlage prüfen»: Kunde, Name, Ort und womit es beginnt. Von einer ähnlichen Anlage
/// kommen nur die Eckdaten. Was an einem einzelnen Gerät hängt, beginnt immer leer.
/// </summary>
public sealed partial class NeueAnlageModell : ObservableObject, IUngespeichert
{
    private const int Zuerst = 3;

    private readonly HauptModell _haupt;
    private readonly Anlagenart _art;
    private readonly Guid? _herkunft;
    private readonly Guid _neueKundenId = Guid.NewGuid();
    private readonly Guid _neueId = Guid.NewGuid();
    private bool _zeigtAlle;
    private bool _verlaesst;

    /// <param name="fuer">Der Kunde, von dessen Seite der Installateur kommt.</param>
    public NeueAnlageModell(HauptModell haupt, Anlagenart art, Guid? fuer)
    {
        _haupt = haupt;
        _art = art;
        _herkunft = fuer;
        Kunden = [new Kundenwahl(null, "Neuer Kunde"), .. haupt.Kunden.Select(k => new Kundenwahl(k.Id, k.Name, k.Zusatz))];
        // Ohne Vorauswahl, wo es etwas zu wählen gibt: Die Anlage landete sonst unbemerkt beim falschen Kunden.
        Kunde = fuer is not null ? Kunden.FirstOrDefault(k => k.Id == fuer) : Kunden.Count == 1 ? Kunden[0] : null;
        BaueVorlagen();
    }

    public string Titel => _art == Anlagenart.Bestand ? "Bestehende Anlage prüfen" : "Neue Anlage";

    public string NameVorschlag => _art == Anlagenart.Bestand ? "Bestehende Anlage" : "Neue Anlage";

    public IReadOnlyList<Kundenwahl> Kunden { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstNeuerKunde))]
    public partial Kundenwahl? Kunde { get; set; }

    public bool IstNeuerKunde => Kunde is { Id: null };

    [ObservableProperty]
    public partial string NeuerName { get; set; } = "";

    [ObservableProperty]
    public partial string? Kundenfehler { get; private set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Ort { get; set; } = "";

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<Vorlage> Vorlagen { get; private set; } = [];

    [ObservableProperty]
    public partial bool HatWeitereVorlagen { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BeginntLeer), nameof(HatVorlage), nameof(VorlagenTitel), nameof(Uebernommen))]
    public partial Anlagenzeile? Von { get; private set; }

    public bool HatVorlage => Von is not null;

    public bool BeginntLeer => Von is null;

    public string VorlagenTitel => Von is { } v ? $"Das kommt von «{v.Name}»" : "Leere Anlage";

    public IReadOnlyList<Uebernahme> Uebernommen
    {
        get
        {
            if (Von?.Anlage.Eckdaten is not { } e)
            {
                return [];
            }

            var liste = new List<Uebernahme>
            {
                new("Leistung", Von.Geraet),
                new("Batterie", Von.Module),
                new("Weiterer Wechselrichter", e.WeitererWechselrichter ? "ja" : "nein"),
                new("Generator", e.Generator ? "ja" : "nein"),
            };
            if (e.Wp > 0)
            {
                liste.Add(new Uebernahme("Solarmodule", $"{e.Wp.ToString(CultureInfo.InvariantCulture)} Wp", true));
            }

            if (e.CosPhi is { } cosPhi)
            {
                liste.Add(new Uebernahme("cos φ laut Netzbetreiber", cosPhi.ToString("0.00", CultureInfo.InvariantCulture), true));
            }

            return liste;
        }
    }

    public string? Ungespeichert => !_verlaesst && new[] { Name, Ort, NeuerName }.Any(t => !string.IsNullOrWhiteSpace(t))
        ? "Die neue Anlage ist noch nicht angelegt." : null;

    partial void OnKundeChanged(Kundenwahl? value)
    {
        Kundenfehler = null;
        BaueVorlagen();
    }

    partial void OnNeuerNameChanged(string value) => Kundenfehler = null;

    [RelayCommand]
    private void WeitereVorlagen()
    {
        _zeigtAlle = true;
        BaueVorlagen();
    }

    [RelayCommand]
    private void Abbrechen()
    {
        _verlaesst = true;
        if (_herkunft is { } id)
        {
            _haupt.OeffneKunde(id);
        }
        else
        {
            _haupt.OeffneBereich(BereichId.Anlagen);
        }
    }

    [RelayCommand]
    private void Anlegen()
    {
        Kundenfehler = Kunde is null ? "Wähle zuerst, zu wem die Anlage gehört."
            : IstNeuerKunde && string.IsNullOrWhiteSpace(NeuerName) ? "Der neue Kunde braucht einen Namen."
            : null;
        if (Kundenfehler is not null)
        {
            return;
        }

        // Ohne Vorlage auch ohne Vorauswahl: Bliebe sie unbemerkt stehen, wären die Sollwerte falsch.
        var anlage = new Anlage(_neueId, string.IsNullOrWhiteSpace(Name) ? NameVorschlag : Name.Trim(), Ort.Trim(),
            _art, Von?.Anlage.Eckdaten ?? Auswahl.Leer, "", "", "", _haupt.Dienste.Jetzt);
        // Immer dieselben Ids: Ein zweiter Versuch legt nichts doppelt an.
        var neuer = IstNeuerKunde ? new Kunde(_neueKundenId, NeuerName.Trim(), "", "", "", "") : null;
        var pruefen = Uebernommen.Where(u => u.Pruefen).Select(u => u.Name == "Solarmodule" ? u.Name : "cos φ").ToList();
        Fehler = null;
        _verlaesst = true;
        try
        {
            _haupt.LegeAn(anlage, neuer, neuer?.Id ?? Kunde!.Id!.Value,
                Von is null || pruefen.Count == 0 ? null
                    : $"Die Eckdaten kommen von «{Von.Name}». Prüfe noch {string.Join(" und ", pruefen)}.");
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _verlaesst = false;
            Fehler = $"Die Anlage ist nicht angelegt: {e.Message}";
        }
    }

    // Zuerst die Anlagen desselben Kunden, dann die zuletzt bearbeiteten.
    private void BaueVorlagen()
    {
        var bisher = Von;
        var modul = _haupt.Dienste.Modul;
        var alle = _haupt.Anlagen
            .Where(z => Auswahl.Schritte(modul, z.Anlage.Eckdaten).Count > 0)
            .OrderByDescending(z => z.Kunde is not null && z.Kunde.Id == Kunde?.Id)
            .ThenByDescending(z => z.Anlage.Geaendert).ThenBy(z => z.Name, StringComparer.CurrentCulture)
            .ToList();
        var gezeigt = alle.Take(_zeigtAlle ? alle.Count : Zuerst).ToList();
        if (bisher is not null && !gezeigt.Contains(bisher))
        {
            gezeigt.Add(bisher);
        }

        HatWeitereVorlagen = gezeigt.Count < alle.Count;
        Vorlagen = [new Vorlage(null, Waehle), .. gezeigt.Select(z => new Vorlage(z, Waehle))];
        Vorlagen.First(v => v.Anlage == bisher).Gewaehlt = true;
    }

    private void Waehle(Vorlage vorlage)
    {
        foreach (var andere in Vorlagen.Where(v => v != vorlage))
        {
            andere.Gewaehlt = false;
        }

        Von = vorlage.Anlage;
    }
}
