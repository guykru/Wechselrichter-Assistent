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
    private readonly HauptModell _haupt;
    private readonly Guid _anlageId;
    private readonly int _hoechstensA;
    private readonly Sollwertsatz _satz;
    private readonly IReadOnlyList<Schritt> _schritte;
    private readonly Nachpruefung _nachpruefung;

    // Besuchte Schritte bleiben, damit eine angefangene Eingabe beim Blättern nicht verloren geht.
    private readonly Dictionary<string, Einrichtungsschritt> _besucht = [];

    private IReadOnlyList<Istwert> _istwerte = [];
    private IReadOnlyList<Entscheidung> _entscheidungen = [];

    public EinrichtungModell(HauptModell haupt, AnlageModell anlage)
    {
        _haupt = haupt;
        _anlageId = anlage.Id;
        var modul = haupt.Dienste.Modul;
        _satz = Auswahl.Berechne(modul, anlage.Eckdaten);
        _schritte = Auswahl.Schritte(modul, anlage.Eckdaten);
        _hoechstensA = modul.Modelle.FirstOrDefault(m => m.Id == anlage.Eckdaten.ModellId)?.GeraeteMaxA ?? 0;
        _nachpruefung = new Nachpruefung(haupt.Dienste.Einstellungen);
        Zellen = [.. _schritte.Select(s => new Schrittzelle(s, Oeffne))];
        LiesStand();

        // Zurückgestellte Schritte kommen erst dran, wenn sonst nichts mehr offen ist.
        Zeige(Zellen.FirstOrDefault(z => z.Stand == Schrittstand.Offen)
            ?? Zellen.FirstOrDefault(z => !z.Erledigt)
            ?? Zellen[0]);
    }

    public IReadOnlyList<Schrittzelle> Zellen { get; }

    [ObservableProperty]
    public partial Einrichtungsschritt Aktuell { get; private set; } = null!;

    /// <summary>Setzt die Ansicht.</summary>
    public IDateidialog? Dialog { get; set; }

    public string? Ungespeichert =>
        _besucht.Values.FirstOrDefault(s => s.HatUngespeichertes) is { } s
            ? $"Bei «{s.Titel}» steht eine Eingabe, die du noch nicht bestätigt hast."
        : _besucht.Values.Any(b => b.Fotos.Laufend > 0) ? "Ein Foto wird noch übernommen."
        : null;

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

        _besucht.Remove(schritt.Id);
        schritt.Dispose();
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

    public void Dispose()
    {
        foreach (var schritt in _besucht.Values)
        {
            schritt.Dispose();
        }
    }

    [RelayCommand]
    private async Task WaehleFotos()
    {
        // Der Schritt von jetzt, auch wenn er während des Kopierens weiterblättert.
        var fotos = Aktuell.Fotos;
        if (Dialog is { } dialog && await dialog.WaehleFotos() is { Count: > 0 } pfade)
        {
            await fotos.Uebernimm(pfade);
        }
    }

    private void Speichere(Einrichtungsschritt schritt)
    {
        // Beim zweiten Bestätigen zuerst öffnen: Ein halb gespeicherter Schritt darf nie erledigt heissen.
        if (Zellen[Index].Stand == Schrittstand.Erledigt)
        {
            Speicher.SetzeSchritt(_anlageId, schritt.Id, Schrittstand.Offen);
        }

        var jetzt = _haupt.Dienste.Jetzt;
        foreach (var feld in schritt.Felder)
        {
            if (feld.Istwert is { } wert)
            {
                Speicher.SpeichereIstwert(new Istwert(_anlageId, feld.Id, wert, jetzt, Herkunft.Abgetippt));
            }

            if (feld.Entscheidung is var (entscheid, begruendung))
            {
                Speicher.SpeichereEntscheidung(new Entscheidung(_anlageId, feld.Id, entscheid, begruendung));
            }
        }

        Speicher.SetzeSchritt(_anlageId, schritt.Id, Schrittstand.Erledigt);
        _nachpruefung.Bestaetigt(_anlageId, schritt.Id);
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
        schritt.WeiterText = Naechster(Index) is null ? "Eingestellt, zum Protokoll" : "Eingestellt, weiter";
        foreach (var z in Zellen)
        {
            z.Aktuell = z == zelle;
        }

        ZurueckCommand.NotifyCanExecuteChanged();
    }

    private Einrichtungsschritt Baue(Schrittzelle zelle) => new(_schritte.First(s => s.Id == zelle.Id), _schritte.Count,
        _satz, _istwerte, _entscheidungen, _hoechstensA, zelle.Stand == Schrittstand.Erledigt, zelle.Nachpruefen,
        new Fotoliste(_haupt, _anlageId, zelle.Id));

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
        _entscheidungen = Speicher.Entscheidungen(_anlageId);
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
