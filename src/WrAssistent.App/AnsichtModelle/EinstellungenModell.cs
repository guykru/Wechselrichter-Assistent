using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.App.Demo;
using WrAssistent.Daten;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Der Bereich «Einstellungen»: Firmendaten, eigene Standardwerte, Ansicht, PDF und Demo-Modus. Sollwerte, Regeln und
/// Sperren stehen bewusst nicht hier. Siehe docs/plan-einstellungen.md.
/// </summary>
public sealed partial class EinstellungenModell : ObservableObject, IUngespeichert, IMitEingaben, IDisposable
{
    private readonly HauptModell _haupt;
    private bool _gleichtAb;

    public EinstellungenModell(HauptModell haupt)
    {
        _haupt = haupt;
        Firma = new Firmenkarte(haupt);
        Geraetepasswort = IstDemo ? null : new Geraetepasswortfeld(haupt, "Anzeigen oder ändern");
        Ansichten =
        [
            new("hell", "Hell", "für draussen", _ => Setze(l => l with { Dunkel = false })),
            new("dunkel", "Dunkel", "für den Technikraum", _ => Setze(l => l with { Dunkel = true })),
        ];
        Schriften =
        [
            Schrift(Schriftgroesse.Normal, "Normal"),
            Schrift(Schriftgroesse.Gross, "Gross"),
            Schrift(Schriftgroesse.SehrGross, "Sehr gross"),
        ];
        Namensformen =
        [
            Form(Dateinamenform.Art, "Art zuerst"),
            Form(Dateinamenform.Datum, "Datum zuerst"),
            Form(Dateinamenform.Kunde, "Kunde zuerst"),
        ];
        GleicheAb();
        LiesStandardwerte();
        PruefeOrdner();

        Wahl Schrift(Schriftgroesse groesse, string titel) =>
            new(groesse.ToString(), titel, "", _ => Setze(l => l with { Schrift = groesse }));

        Wahl Form(Dateinamenform form, string titel) =>
            new(form.ToString(), titel, "", _ => Setze(l => l with { Namensform = form }));
    }

    public Firmenkarte Firma { get; }

    /// <summary>Null in der Demo: Das echte Passwort hat dort nichts verloren.</summary>
    public Geraetepasswortfeld? Geraetepasswort { get; }

    // Eigene Standardwerte

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatStandardwerte))]
    public partial IReadOnlyList<Vorgabezeile> Standardwerte { get; private set; } = [];

    public bool HatStandardwerte => Standardwerte.Count > 0;

    // Dieser Laptop

    public IReadOnlyList<Wahl> Ansichten { get; }

    public IReadOnlyList<Wahl> Schriften { get; }

    public IReadOnlyList<Wahl> Namensformen { get; }

    [ObservableProperty]
    public partial string? Laptopfehler { get; private set; }

    /// <summary>In der Demo gilt der echte Ordner nicht.</summary>
    public bool ZeigtPdf => !IstDemo;

    public string? PdfOrdner => _haupt.PdfOrdner;

    public bool HatOrdner => PdfOrdner is not null;

    [ObservableProperty]
    public partial string? Ordnerhinweis { get; private set; }

    /// <summary>So hiesse das Protokoll einer erfundenen Anlage von heute.</summary>
    public string Beispielname
    {
        get
        {
            var d = _haupt.Dienste;
            var anlage = new Anlage(Guid.Empty, "Haus Beispiel", "", Anlagenart.Neu, Auswahl.Leer, "", "", "", d.Jetzt);
            return ProtokollErsteller.Dateiname(new ProtokollDaten(Berichtsart.Einrichtung, anlage,
                Auswahl.Berechne(d.Modul, Auswahl.Leer), [], [], [], d.Jetzt, [], "", [], [], null, null, [])
            {
                Kunde = "Familie Beispiel",
                Namensform = _haupt.Laptop.Namensform,
            });
        }
    }

    // Demo

    public bool IstDemo => _haupt.IstDemo;

    public string Stand => IstDemo ? "eingeschaltet" : "ausgeschaltet";

    public string? Ungespeichert => Firma.Ungespeichert ?? Geraetepasswort?.Ungespeichert
        ?? Standardwerte.Select(z => z.Ungespeichert).FirstOrDefault(u => u is not null);

    public void UebernimmEingaben() => Firma.Uebernimm();

    public void Dispose() => Firma.Dispose();

    [RelayCommand]
    private async Task OrdnerWaehlen()
    {
        try
        {
            if (_haupt.Dialoge is { } dialoge && await dialoge.WaehleOrdner("Ordner für die PDF wählen") is { } ordner)
            {
                Setze(l => l with { PdfOrdner = ordner });
                PruefeOrdner();
            }
        }
        // Ein Dateifenster, das nicht aufgeht, soll die App nicht beenden.
        catch (Exception e)
        {
            Laptopfehler = $"Der Ordner ist nicht übernommen. {e.Message}";
        }
    }

    [RelayCommand]
    private void OrdnerVergessen()
    {
        Setze(l => l with { PdfOrdner = null });
        PruefeOrdner();
    }

    [RelayCommand]
    private void Einschalten() => _haupt.FrageDemo(Demoschritt.Einschalten);

    [RelayCommand]
    private void Beenden() => _haupt.FrageDemo(Demoschritt.Beenden);

    [RelayCommand]
    private void Zuruecksetzen() => _haupt.FrageDemo(Demoschritt.Zuruecksetzen);

    private void Setze(Func<Laptopwerte, Laptopwerte> aendere)
    {
        if (_gleichtAb)
        {
            return;
        }

        Laptopfehler = _haupt.SpeichereLaptop(aendere);
        GleicheAb();
    }

    // Gewählt ist, was gilt. Liess sich etwas nicht speichern, springt die Auswahl so wieder zurück.
    private void GleicheAb()
    {
        _gleichtAb = true;
        var l = _haupt.Laptop;
        foreach (var (auswahl, id) in new[]
                 {
                     (Ansichten, l.Dunkel ? "dunkel" : "hell"), (Schriften, l.Schrift.ToString()),
                     (Namensformen, l.Namensform.ToString()),
                 })
        {
            foreach (var wahl in auswahl)
            {
                wahl.Gewaehlt = wahl.Id == id;
            }
        }

        _gleichtAb = false;
        OnPropertyChanged(nameof(PdfOrdner));
        OnPropertyChanged(nameof(HatOrdner));
        OnPropertyChanged(nameof(Beispielname));
    }

    private void PruefeOrdner() => Ordnerhinweis = PdfOrdner is { } ordner && !Directory.Exists(ordner)
        ? "Dieser Ordner ist gerade nicht erreichbar. Bis er wieder da ist, fragt die App bei jedem PDF nach dem Ort."
        : null;

    private void LiesStandardwerte() => Standardwerte =
        [.. _haupt.Dienste.Vorgaben.Alle().Select(v => new Vorgabezeile(_haupt.Dienste.Modul, v, Speichere, FrageLoeschen))];

    private string? Speichere(Vorgabe v) => Versuche(() =>
        _haupt.Dienste.Vorgaben.Speichere(v with { Zeit = _haupt.Dienste.Jetzt }), v);

    private void FrageLoeschen(Vorgabe v) => _haupt.Frage("Eigenen Standardwert löschen?",
        "Die App schlägt ihn dann nicht mehr vor. Bei den Anlagen ändert sich nichts.", "Wert löschen", () =>
            _haupt.Meldung = Versuche(() =>
                _haupt.Dienste.Vorgaben.Loesche(v.ModellId, v.BatterieId, v.Module, v.SollwertId), v));

    // Nur die eine Zeile wird neu gebaut, damit eine halbe Eingabe in einer anderen bleibt.
    private string? Versuche(Action aktion, Vorgabe v)
    {
        try
        {
            aktion();
            var neu = _haupt.Dienste.Vorgaben.Lies(v.ModellId, v.BatterieId, v.Module, v.SollwertId);
            Standardwerte =
            [
                .. Standardwerte.SelectMany<Vorgabezeile, Vorgabezeile>(z => !z.Gehoert(v) ? [z]
                    : neu is null ? [] : [new Vorgabezeile(_haupt.Dienste.Modul, neu, Speichere, FrageLoeschen)]),
            ];
            return null;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return $"Das hat nicht geklappt: {e.Message}";
        }
    }
}

/// <summary>Steht im Demo-Modus anstelle eines Bereichs, der die echten Daten betrifft.</summary>
public sealed partial class DemosperreModell(HauptModell haupt, string bereich)
{
    public string Text => $"«{bereich}» betrifft deine echten Daten. Beende zuerst den Demo-Modus.";

    [RelayCommand]
    private void Beenden() => haupt.FrageDemo(Demoschritt.Beenden);
}
