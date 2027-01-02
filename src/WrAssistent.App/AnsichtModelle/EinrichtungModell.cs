using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Zelle der Schrittleiste. Sie führt direkt zu ihrem Schritt.</summary>
public sealed partial class Schrittzelle(Schritt schritt, Action<string> oeffne) : ObservableObject
{
    public string Id { get; } = schritt.Id;

    public int Nr { get; } = schritt.Nr;

    public string Titel { get; } = schritt.Titel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Erledigt), nameof(Name))]
    public partial Schrittstand Stand { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Erledigt), nameof(Name))]
    public partial bool Nachpruefen { get; set; }

    [ObservableProperty]
    public partial bool Aktuell { get; set; }

    public bool Erledigt => Stand == Schrittstand.Erledigt && !Nachpruefen;

    public string Name => $"Schritt {Nr}, {Titel}" + (Nachpruefen ? ", nochmals prüfen"
        : Stand switch
        {
            Schrittstand.Erledigt => ", erledigt",
            Schrittstand.Spaeter => ", später",
            _ => "",
        });

    [RelayCommand]
    private void Oeffne() => oeffne(Id);
}

/// <summary>
/// Führt Schritt für Schritt durch die Einrichtung. Jede Bestätigung ist sofort gespeichert, nach einem
/// Neustart geht es beim ersten offenen Schritt weiter.
/// </summary>
public sealed partial class EinrichtungModell : ObservableObject, IUngespeichert, IDisposable
{
    // Hier verlangt der Wechselrichter sein Passwort.
    private const string Sperrschritt = "sperre";

    private readonly HauptModell _haupt;
    private readonly Guid _anlageId;
    private readonly Anlage _anlage;
    private readonly int _hoechstensA;
    private readonly Sollwertsatz _satz;
    private readonly IReadOnlyList<Schritt> _schritte;
    private readonly Nachpruefung _nachpruefung;
    private readonly Menuenamen _menue;

    // Besuchte Schritte bleiben, damit eine angefangene Eingabe beim Blättern nicht verloren geht.
    private readonly Dictionary<string, Einrichtungsschritt> _besucht = [];

    // Die Fotos bleiben auch nach dem Bestätigen: Vielleicht wird gerade noch eines kopiert.
    private readonly Dictionary<string, Fotoliste> _fotos = [];
    private bool _geschlossen;

    private IReadOnlyList<Istwert> _istwerte = [];
    private IReadOnlyList<Entscheidung> _entscheidungen = [];

    public EinrichtungModell(HauptModell haupt, AnlageModell anlage)
    {
        _haupt = haupt;
        _anlageId = anlage.Id;
        _anlage = anlage.Gespeichert;
        var modul = haupt.Dienste.Modul;
        // Nie mit Eckdaten, die sich nicht speichern liessen.
        var eckdaten = _anlage.Eckdaten;
        _satz = Auswahl.Berechne(modul, eckdaten).FuerEinrichtung();
        _schritte = Auswahl.Schritte(modul, eckdaten);
        _hoechstensA = modul.Modelle.FirstOrDefault(m => m.Id == eckdaten.ModellId)?.GeraeteMaxA ?? 0;
        _nachpruefung = new Nachpruefung(haupt.Dienste.Einstellungen);
        _menue = new Menuenamen(haupt.Dienste.Einstellungen);
        Geraetepasswort = haupt.IstDemo ? null : new Geraetepasswortfeld(haupt, "Gerätepasswort anzeigen");
        Zellen = [.. _schritte.Select(s => new Schrittzelle(s, Oeffne))];
        LiesStand();

        // Zurückgestellte Schritte kommen erst dran, wenn sonst nichts mehr offen ist.
        Zeige(Zellen.FirstOrDefault(z => z.Stand == Schrittstand.Offen)
            ?? Zellen.FirstOrDefault(z => !z.Erledigt)
            ?? Zellen[0]);
    }

    public IReadOnlyList<Schrittzelle> Zellen { get; }

    /// <summary>
    /// Beim ersten Schritt offen, danach auf Knopfdruck, denn das Gerät sperrt sich nach einigen Minuten wieder. Null in
    /// der Demo: Das echte Passwort hat dort nichts verloren.
    /// </summary>
    public Geraetepasswortfeld? Geraetepasswort { get; }

    [ObservableProperty]
    public partial Einrichtungsschritt Aktuell { get; private set; } = null!;

    public string? Ungespeichert =>
        _besucht.Values.FirstOrDefault(s => s.HatUngespeichertes) is { } s
            ? $"Bei «{s.Titel}» steht eine Eingabe, die du noch nicht bestätigt hast."
        : _fotos.Values.Any(f => f.Laufend > 0) ? "Ein Foto wird noch übernommen."
        : Geraetepasswort?.Ungespeichert;

    private AnlagenSpeicher Speicher => _haupt.Dienste.Anlagen;

    private int Index => Zellen.TakeWhile(z => z.Id != Aktuell.Id).Count();

    public void Oeffne(string schrittId)
    {
        if (Zellen.FirstOrDefault(z => z.Id == schrittId) is { } zelle)
        {
            Aktuell.Fehler = Versuche(() => Zeige(zelle));
        }
    }

    /// <summary>
    /// Speichert die Werte und Entscheidungen, danach den Schritt als erledigt. Klappt etwas nicht, bleibt
    /// die Seite stehen, und der Schritt gilt nicht als erledigt.
    /// </summary>
    [RelayCommand]
    public void Bestaetige()
    {
        var schritt = Aktuell;
        if (!schritt.Pruefe())
        {
            schritt.Fehler = "Es fehlt noch etwas. Schau bei den rot markierten Feldern nach.";
            return;
        }

        var fehler = Versuche(() => Speichere(schritt));
        // Auch nach einem Fehler: Die Leiste zeigt, was wirklich gespeichert ist.
        var lesefehler = Versuche(LiesStand);
        schritt.Fehler = fehler is not null ? $"Nicht gespeichert: {fehler}" : lesefehler;
        if (schritt.Fehler is not null)
        {
            return;
        }

        // Der Schritt ist gespeichert, auch wenn sich der Vorschlag für die nächste Anlage nicht merken lässt.
        if (Versuche(() => MerkeWerte(schritt)) is { } merkfehler)
        {
            _haupt.Meldung = $"«{schritt.Titel}» ist gespeichert. Der Vorschlag für die nächste gleiche Anlage ist "
                + $"nicht gemerkt: {merkfehler}";
        }

        // Was eingestellt ist, braucht keine Erinnerung mehr. Klappt das nicht, bleibt sie stehen und lässt sich
        // beim Kunden erledigen.
        Versuche(() =>
        {
            foreach (var erinnerung in Gemerkte(schritt))
            {
                _haupt.Dienste.Erinnerungen.Erledige(erinnerung.Id, _haupt.Dienste.Jetzt);
            }
        });
        _besucht.Remove(schritt.Id);
        GeheWeiter();
    }

    [RelayCommand(CanExecute = nameof(KannZurueck))]
    public void Zurueck()
    {
        if (KannZurueck)
        {
            Oeffne(Zellen[Index - 1].Id);
        }
    }

    private bool KannZurueck => Index > 0;

    /// <summary>Stellt den Schritt zurück. Ein erledigter bleibt erledigt, dann geht es nur weiter.</summary>
    [RelayCommand]
    public void Spaeter()
    {
        var fehler = Versuche(() =>
        {
            if (Zellen[Index].Stand != Schrittstand.Erledigt)
            {
                Speicher.SetzeSchritt(_anlageId, Aktuell.Id, Schrittstand.Spaeter);
                LiesStand();
            }
        });
        Aktuell.Fehler = fehler is null ? null : $"Nicht gespeichert: {fehler}";
        if (fehler is null)
        {
            GeheWeiter();
        }
    }

    // Menünamen

    /// <summary>Menü, Seite und Felder heissen am Display so wie hier. Gilt für jede Anlage mit diesem Modell.</summary>
    [RelayCommand]
    public void MenueBestaetige() => SetzeMenue(bestaetigt: true);

    [RelayCommand]
    public void MenueZuruecknehmen() => SetzeMenue(bestaetigt: false);

    private void SetzeMenue(bool bestaetigt)
    {
        var schritt = Aktuell;
        var regel = _schritte.First(s => s.Id == schritt.Id);
        var modell = _anlage.Eckdaten.ModellId;
        var fehler = Versuche(() =>
        {
            if (bestaetigt)
            {
                _menue.Bestaetige(modell, regel, _haupt.Dienste.Jetzt);
            }
            else
            {
                _menue.NimmZurueck(modell, regel);
            }

            schritt.MenueBestaetigtAm = _menue.BestaetigtAm(modell, regel);
        });
        schritt.Fehler = fehler is null ? null : $"Nicht gespeichert: {fehler}";
    }

    // Erinnern

    /// <summary>Der Schritt ist noch nicht erledigt und noch nicht gemerkt, und die Anlage hat einen Kunden.</summary>
    public bool KannErinnern => _haupt.GewaehlterKunde is not null && !Zellen[Index].Erledigt && !IstGemerkt;

    /// <summary>Zu diesem Schritt steht beim Kunden schon eine offene Erinnerung.</summary>
    public bool IstGemerkt => !Zellen[Index].Erledigt && Gemerkte(Aktuell).Count > 0;

    /// <summary>Stellt den Schritt zurück und merkt ihn beim Kunden. Ab morgen steht er auf der Startseite.</summary>
    [RelayCommand]
    public void Erinnere()
    {
        if (!KannErinnern || _haupt.GewaehlterKunde is not { } kunde)
        {
            return;
        }

        var schritt = Aktuell;
        var morgen = DateOnly.FromDateTime(_haupt.Dienste.Jetzt.Date).AddDays(1);
        var fehler = Versuche(() => _haupt.Dienste.Erinnerungen.Merke(kunde.Id, morgen, Erinnerungstext(schritt)));
        if (fehler is not null)
        {
            schritt.Fehler = $"Nicht gemerkt: {fehler}";
            return;
        }

        Spaeter();
        MeldeErinnern();
    }

    private string Erinnerungstext(Einrichtungsschritt schritt) => $"{_anlage.Name}: {schritt.Titel}";

    private List<Erinnerung> Gemerkte(Einrichtungsschritt schritt) => _haupt.GewaehlterKunde is { } kunde
        ? [.. _haupt.Dienste.Erinnerungen.Kunde(kunde.Id)
            .Where(e => e.Erledigt is null && e.Text == Erinnerungstext(schritt))]
        : [];

    private void MeldeErinnern()
    {
        OnPropertyChanged(nameof(KannErinnern));
        OnPropertyChanged(nameof(IstGemerkt));
    }

    public void Dispose()
    {
        _geschlossen = true;
        foreach (var fotos in _fotos.Values)
        {
            fotos.Dispose();
        }
    }

    // Steht der Schritt nicht mehr da, sähe den Fehler niemand.
    private void ZeigeFotofehler(string schrittId, string fehler)
    {
        if (_geschlossen || Aktuell.Id != schrittId)
        {
            _haupt.Meldung = $"Fotos zu «{Zellen.First(z => z.Id == schrittId).Titel}»: {fehler}";
        }
    }

    private void Speichere(Einrichtungsschritt schritt)
    {
        var jetzt = _haupt.Dienste.Jetzt;
        _haupt.Dienste.Entscheide.BestaetigeSchritt(_anlageId, schritt.Id, _satz,
            [.. schritt.Felder.Where(f => f.Istwert is not null)
                .Select(f => new Istwert(_anlageId, f.Id, f.Istwert!, jetzt, Herkunft.Abgetippt))],
            [.. schritt.Felder.Where(f => f.Entscheidung is not null).Select(f =>
                new Entscheidung(_anlageId, f.Id, f.Entscheidung!.Value.Entscheid, f.Entscheidung.Value.Begruendung))]);
        // Was der Schritt bestätigt, steht am Gerät.
        foreach (var feld in schritt.Felder.Where(f => f.Istwert is not null))
        {
            _haupt.Dienste.Vorgesehen.Vergiss(_anlageId, feld.Id);
        }

        _nachpruefung.Bestaetigt(_anlageId, _schritte.First(s => s.Id == schritt.Id), _satz, Speicher.Schritte(_anlageId));
    }

    // Gemerkt wird erst, was am Gerät eingestellt und bestätigt ist.
    private void MerkeWerte(Einrichtungsschritt schritt)
    {
        var e = _anlage.Eckdaten;
        foreach (var f in schritt.Felder.Where(f => f.Istwert is not null && Vorgabewerte.Passt(f.Soll)))
        {
            _haupt.Dienste.Vorgaben.Speichere(new Vorgabe(e.ModellId, e.BatterieId, e.Module, f.Id, f.Istwert!,
                _haupt.Dienste.Jetzt));
        }
    }

    // Zum nächsten Schritt, der noch etwas braucht, am Ende zum Protokoll. Dort steht, was offen blieb.
    private void GeheWeiter()
    {
        var naechster = Naechster(Index);
        Oeffne((naechster ?? Zellen[Index]).Id);
        if (naechster is null)
        {
            _haupt.OeffneReiter(ReiterId.Protokoll);
        }
    }

    private Schrittzelle? Naechster(int index) => Zellen.Skip(index + 1).FirstOrDefault(z => !z.Erledigt);

    private void Zeige(Schrittzelle zelle)
    {
        if (!_besucht.TryGetValue(zelle.Id, out var schritt))
        {
            schritt = _besucht[zelle.Id] = Baue(zelle);
        }

        Aktuell = schritt;
        ZeigeGeraetepasswort(zelle.Id == Sperrschritt);
        schritt.WeiterText = Naechster(Index) is null ? "Eingestellt, zum Protokoll" : "Eingestellt, weiter";
        foreach (var z in Zellen)
        {
            z.Aktuell = z == zelle;
        }

        ZurueckCommand.NotifyCanExecuteChanged();
        MeldeErinnern();
    }

    private void ZeigeGeraetepasswort(bool offen)
    {
        // Eine halbe Eingabe bleibt beim Blättern stehen.
        if (Geraetepasswort is not { Ungespeichert: null } feld)
        {
            return;
        }

        (offen ? feld.OeffnenCommand : feld.SchliessenCommand).Execute(null);
    }

    private Einrichtungsschritt Baue(Schrittzelle zelle) => new(_schritte.First(s => s.Id == zelle.Id), _schritte.Count,
        _satz, _istwerte, _entscheidungen, _hoechstensA, zelle.Stand == Schrittstand.Erledigt, zelle.Nachpruefen,
        _haupt.Dienste.Eckdatenwechsel.Nochmals(_anlageId, _anlage.Eckdaten, auchLeistung: true),
        Vorgabewerte.Lies(_haupt.Dienste, _anlage.Eckdaten, _satz), Fotos(zelle.Id),
        _menue.BestaetigtAm(_anlage.Eckdaten.ModellId, _schritte.First(s => s.Id == zelle.Id)),
        (id, wert) => _haupt.Dienste.Modul.PruefeEingabe(_anlage.Eckdaten, id, wert)?.Text);

    private Fotoliste Fotos(string schrittId) => _fotos.TryGetValue(schrittId, out var fotos) ? fotos
        : _fotos[schrittId] = new Fotoliste(_haupt, _anlageId, schrittId, f => ZeigeFotofehler(schrittId, f));

    private void LiesStand()
    {
        var staende = Speicher.Schritte(_anlageId);
        var betroffen = _nachpruefung.Betroffen(_anlageId, _schritte, _satz, staende);
        foreach (var zelle in Zellen)
        {
            zelle.Stand = staende.GetValueOrDefault(zelle.Id, Schrittstand.Offen);
            zelle.Nachpruefen = betroffen.Any(s => s.Id == zelle.Id);
        }

        _istwerte = Speicher.Istwerte(_anlageId);
        _entscheidungen = [.. _haupt.Dienste.Entscheide.Gueltige(_anlageId, _satz,
            Pruefstand.Lies(_haupt.Dienste, _anlage)?.Vorschlaege ?? []).Values];
    }

    private static string? Versuche(Action aktion)
    {
        try
        {
            aktion();
            return null;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return e.Message;
        }
    }
}
