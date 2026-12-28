using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Filter über der Kundenliste, mit der Anzahl Anlagen.</summary>
public sealed partial class Standfilter(string name, int anzahl, Anlagenstand? stand, Action gewaehlt) : ObservableObject
{
    public string Name { get; } = name;

    public int Anzahl { get; } = anzahl;

    /// <summary>Null heisst alle.</summary>
    public Anlagenstand? Stand { get; } = stand;

    public string Text => $"{Name} {Anzahl}";

    [ObservableProperty]
    public partial bool Gewaehlt { get; set; }

    partial void OnGewaehltChanged(bool value)
    {
        if (value)
        {
            gewaehlt();
        }
    }
}

/// <summary>Die Startseite: die laufende Einrichtung und alle Kunden mit ihren Anlagen.</summary>
public sealed partial class StartModell : ObservableObject
{
    private readonly HauptModell _haupt;
    private readonly Dictionary<Guid, Gruppenzeile> _zeilen;

    public StartModell(HauptModell haupt)
    {
        _haupt = haupt;
        _zeilen = haupt.Anlagen.ToDictionary(z => z.Anlage.Id,
            z => new Gruppenzeile(z, new Zuordnung(haupt, z), z.Kunde is null));
        Backup = haupt.Backup;
        MahntNicht = haupt.IstDemo;
        Laufende = haupt.Anlagen
            .Where(z => z.ZeigtFortschritt && z.Fortschritt.Aktuell is not null)
            .OrderByDescending(z => z.Fortschritt.Begonnen)
            .ThenByDescending(z => z.Anlage.Geaendert)
            .FirstOrDefault();
        Filter =
        [
            BaueFilter("Alle", null),
            BaueFilter("In Arbeit", Anlagenstand.InArbeit),
            BaueFilter("Prüfung offen", Anlagenstand.PruefungOffen),
            BaueFilter("Fertig", Anlagenstand.Fertig),
        ];
        Filter[0].Gewaehlt = true;
        LiesFaellige();
        FirmwareText = FirmwareModell.Abweichende(haupt) is > 0 and var n ? $"Firmware, {n} prüfen" : "Firmware";
    }

    /// <summary>Der Knopf zur Firmware-Übersicht. Er nennt, wie viele Anlagen abweichen.</summary>
    public string FirmwareText { get; }

    /// <summary>Im Demo-Modus gibt es weder echte Daten zu sichern noch zu schützen.</summary>
    public bool MahntNicht { get; }

    // Erinnerungen

    /// <summary>Erinnerungen von heute und früher, die älteste zuerst. Kommende stehen beim Kunden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFaellige))]
    public partial IReadOnlyList<Erinnerungszeile> Faellige { get; private set; } = [];

    public bool HatFaellige => Faellige.Count > 0;

    [ObservableProperty]
    public partial string? Erinnerungsfehler { get; private set; }

    private void LiesFaellige()
    {
        var dienste = _haupt.Dienste;
        var namen = _haupt.Kunden.ToDictionary(k => k.Id, k => k.Name);
        Faellige =
        [
            .. dienste.Erinnerungen.Offene()
                .Where(e => Erinnerungszeile.Faellig(e, dienste) && namen.ContainsKey(e.KundeId))
                .Select(e => new Erinnerungszeile(e, namen[e.KundeId], true)
                {
                    Erledige = new RelayCommand(() => Erledige(e)),
                    OeffneKunde = new RelayCommand(() => _haupt.OeffneKunde(e.KundeId)),
                }),
        ];
    }

    private void Erledige(Erinnerung erinnerung)
    {
        try
        {
            _haupt.Dienste.Erinnerungen.Erledige(erinnerung.Id, _haupt.Dienste.Jetzt);
            Erinnerungsfehler = null;
            LiesFaellige();
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Erinnerungsfehler = $"Nicht gespeichert: {e.Message}";
        }
    }

    public bool HatEintraege => _haupt.Anlagen.Count + _haupt.Kunden.Count > 0;

    public bool IstLeer => !HatEintraege;

    // Suche

    [ObservableProperty]
    public partial string Suche { get; set; } = "";

    partial void OnSucheChanged(string value) => BaueGruppen();

    public IReadOnlyList<Standfilter> Filter { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NichtsGefunden))]
    public partial IReadOnlyList<Kundengruppe> Gruppen { get; private set; } = [];

    public bool NichtsGefunden => HatEintraege && Gruppen.Count == 0;

    [RelayCommand]
    private void AlleZeigen()
    {
        Suche = "";
        Filter[0].Gewaehlt = true;
    }

    private Standfilter BaueFilter(string name, Anlagenstand? stand)
    {
        Standfilter? filter = null;
        filter = new Standfilter(name, _haupt.Anlagen.Count(z => stand is null || z.Einordnung == stand), stand, () =>
        {
            foreach (var anderer in Filter.Where(f => f != filter))
            {
                anderer.Gewaehlt = false;
            }

            BaueGruppen();
        });
        return filter;
    }

    private void BaueGruppen()
    {
        var stand = Filter.FirstOrDefault(f => f.Gewaehlt)?.Stand;
        // Jedes Wort muss vorkommen, egal wo: «beispiel meilen» findet auch «Familie Beispiel» in Meilen.
        var worte = Suche.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Passt(params string?[] texte) => worte.All(w =>
            texte.Any(t => t is not null && t.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        List<Gruppenzeile> Gefiltert(IEnumerable<Anlagenzeile> zeilen, Kunde? k) =>
        [
            .. zeilen.Where(z => (stand is null || z.Einordnung == stand)
                    && Passt(z.Name, z.Ort, z.Anlage.Seriennummer, k?.Name, k?.Adresse, k?.Telefon, k?.Email))
                .Select(z => _zeilen[z.Anlage.Id]),
        ];

        var gruppen = new List<Kundengruppe>();
        foreach (var kunde in _haupt.Kunden)
        {
            var alle = _haupt.Anlagen.Where(z => z.Kunde?.Id == kunde.Id).ToList();
            var gezeigt = Gefiltert(alle, kunde);
            if (gezeigt.Count > 0 || (alle.Count == 0 && stand is null
                && Passt(kunde.Name, kunde.Adresse, kunde.Telefon, kunde.Email)))
            {
                var teile = new[] { kunde.Adresse, Kundengruppe.Anzahl(alle.Count) }.Where(t => t.Length > 0);
                gruppen.Add(new Kundengruppe(kunde.Name, string.Join(", ", teile), false, gezeigt,
                    new RelayCommand(() => _haupt.OeffneKunde(kunde.Id))));
            }
        }

        if (Gefiltert(_haupt.Anlagen.Where(z => z.Kunde is null), null) is { Count: > 0 } ohne)
        {
            gruppen.Add(new Kundengruppe("Noch ohne Kunde", "Aus der bisherigen Liste übernommen", true, ohne, null));
        }

        Gruppen = gruppen;
    }

    // Laufende Einrichtung

    /// <summary>Die Einrichtung, die zuletzt lief. Angefangene kommen vor neuen.</summary>
    public Anlagenzeile? Laufende { get; }

    public bool HatLaufende => Laufende is not null;

    public string LaufendeZeile => Laufende is { } l
        ? $"{(l.Kunde is { } k ? $"{k.Name}, " : "")}{l.Name}, Schritt {l.Fortschritt.Aktuell!.Nr} von {l.Fortschritt.Anzahl}"
        : "";

    public string LaufenderSchritt => Laufende?.Fortschritt.Aktuell?.Titel ?? "";

    public string FortsetzenText => Laufende is not { KannEinrichten: true } ? "Anlage öffnen"
        : Laufende.Fortschritt.Begonnen ? "Einrichtung fortsetzen"
        : "Einrichtung starten";

    [RelayCommand]
    private void Fortsetzen()
    {
        if (Laufende is { } l)
        {
            _haupt.OeffneAnlage(l.Anlage.Id, l.KannEinrichten ? ReiterId.Einrichtung : ReiterId.Anlage);
        }
    }

    /// <summary>Stand des Backups. Darin steht auch, ob es schon eingerichtet ist.</summary>
    public Backupdienst Backup { get; }

    public Schutzstand Schutz => _haupt.Schutz;

    [RelayCommand]
    private void ZumBackup() => _haupt.OeffneBereich(BereichId.Backup);

    [RelayCommand]
    private void ZumDatenschutz() => _haupt.OeffneBereich(BereichId.Datenschutz);

    [RelayCommand]
    private void ZurFirmware() => _haupt.OeffneFirmware();

    [RelayCommand]
    private void NeuerKunde() => _haupt.NeuerKunde();

    [RelayCommand]
    private void NeueAnlage() => _haupt.NeueAnlage();

    [RelayCommand]
    private void BestehendePruefen() => _haupt.BestehendePruefen();
}
