using System.Data.Common;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Was die Kopfzeile zum Backup zeigt.</summary>
public sealed record Sicherungsstand(string Text, bool Gesichert);

/// <summary>Ein Knopf der Navigation, in der Kopfzeile oder bei einer Anlage.</summary>
public sealed partial class NavigationsEintrag(string id, string name, Action<string> oeffne) : ObservableObject
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IstAktiv { get; set; }

    [RelayCommand]
    private void Oeffne() => oeffne(Id);
}

/// <summary>
/// Der Rahmen der App: welche Seite offen ist, welche Anlage gewählt ist, und was darüber liegt
/// (Rückfrage, Meldung). Was es an Seiten gibt, steht im <see cref="Ansichtsregister"/>.
/// </summary>
public sealed partial class HauptModell : ObservableObject, IDisposable
{
    private readonly IReadOnlyList<Bereich> _bereiche;
    private readonly IReadOnlyList<Reiter> _reiter;

    public HauptModell(Dienste dienste, Ansichtsregister register)
    {
        Dienste = dienste;
        Register = register;
        _bereiche = register.BereicheSortiert;
        _reiter = register.ReiterSortiert;
        Bereiche = [.. _bereiche.Select(b => new NavigationsEintrag(b.Id, b.Name, OeffneBereich))];
        Backup = new Backupdienst(dienste);
        Sicherung = Backup.Kopf;
        Backup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Backupdienst.Kopf))
            {
                Sicherung = Backup.Kopf;
            }
        };
        ZeigeBereich(_bereiche[0].Id);
    }

    /// <summary>Erstellt die Sicherungen und kennt ihren Stand.</summary>
    public Backupdienst Backup { get; }

    /// <summary>
    /// Ersetzt alle Daten durch eine Sicherung, Datei, Passwort und Anzahl fehlender Fotos. Das macht das Fenster, weil dafür auch
    /// dieses Modell geschlossen wird.
    /// </summary>
    public Action<string, string, int>? StelleWiederHer { get; set; }

    public Dienste Dienste { get; }

    public Ansichtsregister Register { get; }

    /// <summary>Dateiauswahl, setzt das Fenster. Ohne Fenster gibt es keine.</summary>
    public IDateidialoge? Dialoge { get; set; }

    public IReadOnlyList<NavigationsEintrag> Bereiche { get; }

    /// <summary>Die Ansichten zur gewählten Anlage.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<NavigationsEintrag> Reiter { get; private set; } = [];

    /// <summary>Das Modell der offenen Seite.</summary>
    [ObservableProperty]
    public partial object? Inhalt { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<Anlagenzeile> Anlagen { get; private set; } = [];

    /// <summary>Die offene Anlage, null in den Bereichen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAnlage))]
    public partial AnlageModell? Gewaehlt { get; private set; }

    public bool ZeigtAnlage => Gewaehlt is not null;

    /// <summary>Folgt dem <see cref="Backup"/>.</summary>
    [ObservableProperty]
    public partial Sicherungsstand Sicherung { get; set; } = new("Noch nicht gesichert", false);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatKeineRueckfrage))]
    public partial Rueckfrage? Rueckfrage { get; private set; }

    public bool HatKeineRueckfrage => Rueckfrage is null;

    /// <summary>Eine Meldung oben auf der Seite, bis man sie schliesst.</summary>
    [ObservableProperty]
    public partial string? Meldung { get; set; }

    /// <summary>Die Meldung nennt einen Erfolg und keinen Fehler.</summary>
    [ObservableProperty]
    public partial bool MeldungIstGut { get; private set; }

    public void MeldeErfolg(string text)
    {
        Meldung = text;
        MeldungIstGut = true;
    }

    partial void OnMeldungChanged(string? value) => MeldungIstGut = false;

    /// <summary>Ein Satz, wenn beim Schliessen Eingaben verloren gingen, sonst null.</summary>
    public string? Ungespeichert =>
        (Inhalt as IUngespeichert)?.Ungespeichert ?? Gewaehlt?.Ungespeichert;

    /// <summary>Speichert, was in Textfeldern steht. Siehe <see cref="IMitEingaben"/>.</summary>
    public void UebernimmEingaben()
    {
        (Inhalt as IMitEingaben)?.UebernimmEingaben();
        if (Gewaehlt != Inhalt)
        {
            Gewaehlt?.UebernimmEingaben();
        }
    }

    public static bool IstSpeicherfehler(Exception e) =>
        e is DbException or IOException or UnauthorizedAccessException or AnlageUnbekannt or JsonException;

    /// <summary>Gibt es diesen Reiter in dieser Version der App?</summary>
    public bool IstAngemeldet(string reiterId) => _reiter.Any(r => r.Id == reiterId);

    public void OeffneBereich(string id) =>
        Verlasse(anlageBleibt: false, () => Versuche(() => ZeigeBereich(id)));

    public void OeffneAnlage(Guid id, string reiterId = ReiterId.Anlage) =>
        Verlasse(anlageBleibt: false, () => ZeigeAnlage(id, reiterId));

    public void OeffneReiter(string id)
    {
        UebernimmEingaben();
        if (Gewaehlt is { Speicherfehler: not null } anlage && Inhalt == anlage)
        {
            // Die anderen Seiten dürfen nicht mit Eckdaten rechnen, die nirgends stehen.
            Frage("Ohne die letzte Änderung weiter?",
                "Die letzte Änderung liess sich nicht speichern. Gehst du weiter, gilt wieder, was gespeichert ist.",
                "Ohne Änderung weiter", () => ZeigeAnlage(anlage.Id, id), "Zurück zur Eingabe");
            return;
        }

        Verlasse(anlageBleibt: true, () => Versuche(() => ZeigeReiter(id)));
    }

    [RelayCommand]
    public void NeueAnlage() => LegeAn("Neue Anlage", Anlagenart.Neu);

    [RelayCommand]
    public void BestehendePruefen() => LegeAn("Bestehende Anlage", Anlagenart.Bestand);

    /// <summary>Legt eine Rückfrage über die Seite. <paramref name="ja"/> läuft erst nach der Zustimmung.</summary>
    public void Frage(string titel, string text, string jaText, Action ja, string neinText = "Abbrechen") =>
        Rueckfrage = new Rueckfrage(titel, text, jaText, neinText,
            () =>
            {
                Rueckfrage = null;
                ja();
            },
            () => Rueckfrage = null);

    public void FrageLoeschen(AnlageModell anlage) => Frage(
        $"«{anlage.Name}» löschen?",
        "Eckdaten, Fortschritt, abgetippte Werte und Fotos dieser Anlage werden gelöscht. " +
        "Das lässt sich nicht rückgängig machen.",
        "Anlage löschen", () => Loesche(anlage.Id));

    /// <summary>Ruft das <see cref="AnlageModell"/> nach jeder Änderung auf.</summary>
    internal void AnlageGeaendert(AnlageModell anlage)
    {
        if (anlage == Gewaehlt)
        {
            AktualisiereReiter();
        }
    }

    [RelayCommand]
    private void SchliesseMeldung() => Meldung = null;

    public void Dispose()
    {
        RaeumeInhaltAuf();
        Gewaehlt = null;
        Backup.Dispose();
        Dienste.Dispose();
    }

    private void LegeAn(string name, Anlagenart art) => Verlasse(anlageBleibt: false, () => Versuche(() =>
    {
        // Ohne Vorauswahl: Bliebe sie unbemerkt stehen, wären die Sollwerte falsch.
        var anlage = new Anlage(Guid.NewGuid(), name, "", art, Auswahl.Leer, "", "", "", Dienste.Jetzt);
        Dienste.Anlagen.Speichere(anlage);
        ZeigeAnlage(anlage.Id, ReiterId.Anlage);
    }));

    private void Loesche(Guid id) => Versuche(() =>
    {
        string? rest = null;
        try
        {
            Dienste.Fotos.LoescheAlle(id);
        }
        catch (FotoFehler e)
        {
            // Die Einträge sind weg, nur Dateien blieben liegen. Der Text nennt sie.
            rest = e.Message;
        }

        Dienste.Anlagen.Loesche(id);
        new Nachpruefung(Dienste.Einstellungen).Vergiss(id);
        Dienste.Eckdatenwechsel.Vergiss(id);
        Dienste.Entscheide.Vergiss(id);
        ZeigeBereich(BereichId.Anlagen);
        Meldung = rest;
    });

    // Fragt nach, wenn auf der Seite noch etwas Ungespeichertes steht.
    private void Verlasse(bool anlageBleibt, Action weiter)
    {
        UebernimmEingaben();
        var grund = anlageBleibt && Inhalt == Gewaehlt ? null
            : anlageBleibt ? (Inhalt as IUngespeichert)?.Ungespeichert
            : Ungespeichert;
        if (grund is null)
        {
            weiter();
        }
        else
        {
            Frage("Seite trotzdem verlassen?", grund, "Trotzdem verlassen", weiter, "Zurück zur Eingabe");
        }
    }

    partial void OnGewaehltChanged(AnlageModell? oldValue, AnlageModell? newValue) => oldValue?.Dispose();

    private void ZeigeBereich(string id)
    {
        LadeAnlagen();
        Gewaehlt = null;
        Reiter = [];
        ZeigeInhalt(() => _bereiche.First(b => b.Id == id).Modell(this));
        Markiere(Bereiche, id);
    }

    private void ZeigeAnlage(Guid id, string reiterId) => Versuche(() =>
    {
        LadeAnlagen();
        if (Anlagen.FirstOrDefault(z => z.Anlage.Id == id) is not { } zeile)
        {
            ZeigeBereich(BereichId.Anlagen);
            Meldung = "Diese Anlage gibt es nicht mehr.";
            return;
        }

        RaeumeInhaltAuf();
        Gewaehlt = new AnlageModell(this, zeile.Anlage);
        Reiter = [];
        AktualisiereReiter();
        ZeigeReiter(reiterId);
        Markiere(Bereiche, BereichId.Anlagen);
    });

    private void ZeigeReiter(string id)
    {
        if (Gewaehlt is not { } anlage)
        {
            return;
        }

        // Ein Reiter, den es für diese Anlage nicht gibt, führt zu den Eckdaten.
        var reiter = _reiter.FirstOrDefault(r => r.Id == id && r.Sichtbar(anlage))
            ?? _reiter.First(r => r.Id == ReiterId.Anlage);
        if (reiter.Id == ReiterId.Anlage)
        {
            anlage.Aktualisiere();
        }

        ZeigeInhalt(() => reiter.Modell(this, anlage));
        Markiere(Reiter, reiter.Id);
    }

    private void AktualisiereReiter()
    {
        var sichtbar = _reiter.Where(r => r.Sichtbar(Gewaehlt!)).ToList();
        if (sichtbar.Select(r => r.Id).SequenceEqual(Reiter.Select(r => r.Id)))
        {
            return;
        }

        var aktiv = Reiter.FirstOrDefault(r => r.IstAktiv)?.Id;
        Reiter = [.. sichtbar.Select(r => new NavigationsEintrag(r.Id, r.Name, OeffneReiter))];
        Markiere(Reiter, aktiv);
    }

    // Das alte Modell gibt seine Verbindung frei, bevor das neue eine öffnet. Scheitert das neue, steht statt
    // einer leeren Seite das Nächstliegende da, die Meldung kommt vom Aufrufer.
    private void ZeigeInhalt(Func<object> baue)
    {
        RaeumeInhaltAuf();
        try
        {
            Inhalt = baue();
        }
        catch (Exception e) when (IstSpeicherfehler(e))
        {
            Inhalt = Gewaehlt ?? (object)new StartModell(this);
            Markiere(Reiter, ReiterId.Anlage);
            Markiere(Bereiche, BereichId.Anlagen);
            throw;
        }
    }

    // Jede Seite bekommt beim Öffnen ein frisches Modell. Das alte darf Zeitgeber und Verbindungen schliessen.
    private void RaeumeInhaltAuf()
    {
        // Die Anlage selbst bleibt offen, solange sie gewählt ist, auch hinter einem anderen Reiter.
        if (Inhalt != Gewaehlt)
        {
            (Inhalt as IDisposable)?.Dispose();
        }

        Inhalt = null;
    }

    private void LadeAnlagen() => Anlagen =
    [
        .. Dienste.Anlagen.Alle().Select(a =>
        {
            var schritte = Auswahl.Schritte(Dienste.Modul, a.Eckdaten);
            var staende = Dienste.Anlagen.Schritte(a.Id);
            return new Anlagenzeile(this, a, schritte, staende, new Nachpruefung(Dienste.Einstellungen)
                .Betroffen(a.Id, schritte, Auswahl.Berechne(Dienste.Modul, a.Eckdaten), staende));
        }),
    ];

    private void Versuche(Action aktion)
    {
        try
        {
            aktion();
        }
        catch (Exception e) when (IstSpeicherfehler(e))
        {
            Meldung = $"Das hat nicht geklappt: {e.Message}";
        }
    }

    private static void Markiere(IReadOnlyList<NavigationsEintrag> eintraege, string? aktiv)
    {
        foreach (var eintrag in eintraege)
        {
            eintrag.IstAktiv = eintrag.Id == aktiv;
        }
    }
}
