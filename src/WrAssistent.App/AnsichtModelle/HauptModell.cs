using System.Data.Common;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.App.Demo;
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
        _reiter = [.. register.ReiterSortiert.Where(r => r.ImDemo || !dienste.IstDemo)];
        Bereiche = [.. _bereiche.Select(b => new NavigationsEintrag(b.Id, b.Name, OeffneBereich))];
        Schutz = new Schutzstand(dienste.Schutz, dienste.Datenordner);
        Laptop = dienste.Laptop.Lies();
        new Pdfansicht(dienste).Raeume();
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

    /// <summary>Ob Windows die Kundendaten schützt.</summary>
    public Schutzstand Schutz { get; }

    /// <summary>
    /// Ersetzt alle Daten durch eine Sicherung, Datei, Passwort und Anzahl fehlender Fotos. Das macht das Fenster, weil dafür auch
    /// dieses Modell geschlossen wird.
    /// </summary>
    public Action<string, string, int>? StelleWiederHer { get; set; }

    /// <summary>Schliesst die App, setzt das Fenster. Für das Update, das sie ersetzt und wieder öffnet.</summary>
    public Action? Schliesse { get; set; }

    /// <summary>Wechselt zwischen echten Daten und Demo. Das macht das Fenster, weil dafür auch dieses Modell geschlossen wird.</summary>
    public Action<Demoschritt>? SchalteDemo { get; set; }

    /// <summary>Alles, was zu sehen ist, ist erfunden.</summary>
    public bool IstDemo => Dienste.IstDemo;

    public Dienste Dienste { get; }

    /// <summary>Ansicht, Schrift und Ablage für PDF auf diesem Rechner. Das Fenster folgt jeder Änderung.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PdfOrdner))]
    public partial Laptopwerte Laptop { get; private set; }

    /// <summary>Null: Die App fragt nach dem Ort. In der Demo immer, sonst lägen Beispiele zwischen echten Protokollen.</summary>
    public string? PdfOrdner => IstDemo ? null : Laptop.PdfOrdner;

    /// <returns>Null, oder warum es nicht ging. Dann gilt weiter, was vorher galt.</returns>
    public string? SpeichereLaptop(Func<Laptopwerte, Laptopwerte> aendere)
    {
        try
        {
            var neu = aendere(Laptop);
            Dienste.Laptop.Speichere(neu);
            Laptop = neu;
            return null;
        }
        catch (Exception e) when (IstSpeicherfehler(e))
        {
            return $"Nicht gespeichert: {e.Message}";
        }
    }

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

    [ObservableProperty]
    public partial IReadOnlyList<Kunde> Kunden { get; private set; } = [];

    /// <summary>Die offene Anlage, null in den Bereichen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAnlage), nameof(GewaehlterKunde), nameof(HatGewaehltenKunden))]
    public partial AnlageModell? Gewaehlt { get; private set; }

    public bool ZeigtAnlage => Gewaehlt is not null;

    /// <summary>Wem die offene Anlage gehört. Über ihrem Namen führt ein Link zu ihm.</summary>
    public Kunde? GewaehlterKunde => Gewaehlt is { } a ? Anlagen.FirstOrDefault(z => z.Anlage.Id == a.Id)?.Kunde : null;

    public bool HatGewaehltenKunden => GewaehlterKunde is not null;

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

    /// <summary>Was gerade läuft und eine zweite solche Arbeit ausschliesst, null in Ruhe.</summary>
    [ObservableProperty]
    public partial Vorgang? Vorgang { get; set; }

    /// <summary>Warum man die App jetzt besser nicht schliesst, sonst null.</summary>
    public string? Schliessgrund => Vorgang?.Warnung ?? Ungespeichert;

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
        e is DbException or IOException or UnauthorizedAccessException or AnlageUnbekannt or KundeUnbekannt
            or JsonException;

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

    public void OeffneKunde(Guid id) => Verlasse(anlageBleibt: false, () => ZeigeKunde(id));

    [RelayCommand]
    private void OeffneGewaehltenKunden()
    {
        if (GewaehlterKunde is { } kunde)
        {
            OeffneKunde(kunde.Id);
        }
    }

    public void NeuerKunde() => Verlasse(anlageBleibt: false, () => ZeigeSeite(() => new KundeModell(this, null)));

    /// <summary>Die Firmware aller Anlagen.</summary>
    public void OeffneFirmware() => Verlasse(anlageBleibt: false, () => ZeigeSeite(() => new FirmwareModell(this)));

    public void NeueAnlage() => NeueAnlageFuer(null);

    public void NeueAnlageFuer(Kunde? kunde) => Verlasse(anlageBleibt: false,
        () => ZeigeSeite(() => new NeueAnlageModell(this, Anlagenart.Neu, kunde?.Id)));

    public void BestehendePruefen() => Verlasse(anlageBleibt: false,
        () => ZeigeSeite(() => new NeueAnlageModell(this, Anlagenart.Bestand, null)));

    /// <summary>Speichert die Anlage bei ihrem Kunden und öffnet sie. Fehler gehen an die Seite zurück.</summary>
    /// <param name="neuer">Ein neuer Kunde, der dabei entsteht.</param>
    internal void LegeAn(Anlage anlage, Kunde? neuer, Guid kundeId, string? hinweis)
    {
        Dienste.Kunden.LegeAn(anlage, neuer, kundeId);
        ZeigeAnlage(anlage.Id, ReiterId.Anlage);
        if (hinweis is not null)
        {
            MeldeErfolg(hinweis);
        }
    }

    /// <summary>Gibt der Anlage einen Kunden. Ein neuer entsteht dabei, und seine Seite geht zum Ergänzen auf.</summary>
    internal void OrdneZu(Anlage anlage, Kunde kunde, bool istNeu = false) => Versuche(() =>
    {
        Dienste.Kunden.OrdneZu(anlage.Id, kunde.Id, istNeu ? kunde : null);
        if (istNeu)
        {
            ZeigeKunde(kunde.Id, bearbeiten: true);
        }
        else
        {
            ZeigeBereich(BereichId.Anlagen);
        }

        MeldeErfolg($"«{anlage.Name}» gehört jetzt zu {kunde.Name}.");
    });

    /// <summary>Löscht den Kunden samt Anlagen, Fotos und Verlauf. Die Rückfrage kommt vorher.</summary>
    internal void LoescheKunde(Kunde kunde) => OhneVorgang(() =>
    {
        var (anlagen, fotos) = Dienste.Kunden.Loesche(kunde.Id);
        var rest = LoescheDateien(fotos);
        foreach (var anlage in anlagen)
        {
            Vergiss(anlage);
        }

        ZeigeBereich(BereichId.Anlagen);
        if (rest is not null)
        {
            Meldung = $"«{kunde.Name}» ist gelöscht. {rest}";
        }
        else
        {
            MeldeErfolg($"«{kunde.Name}» ist gelöscht.");
        }
    });

    /// <summary>Legt eine Rückfrage über die Seite. <paramref name="ja"/> läuft erst nach der Zustimmung.</summary>
    public void Frage(string titel, string text, string jaText, Action ja, string neinText = "Abbrechen") =>
        Rueckfrage = new Rueckfrage(titel, text, jaText, neinText,
            () =>
            {
                Rueckfrage = null;
                ja();
            },
            () => Rueckfrage = null);

    /// <summary>Was ein Löschen nicht erreicht, für die Rückfragen.</summary>
    internal const string BleibtNochStehen =
        "In älteren Backups, in Kopien unter «Datenschutz» und in weitergegebenen PDF bleiben die Daten.";

    /// <summary>Fragt nach und wechselt dann, siehe <see cref="SchalteDemo"/>.</summary>
    public void FrageDemo(Demoschritt schritt) => OhneVorgang(() =>
    {
        var (titel, text, ja) = schritt switch
        {
            Demoschritt.Einschalten => ("Demo-Modus einschalten?",
                "Die App legt eine eigene Datenbank mit erfundenen Kunden und Anlagen an und wechselt dorthin. "
                + "Deine echten Daten bleiben unverändert. Solange die Demo läuft, macht die App kein Backup.",
                "Einschalten"),
            Demoschritt.Beenden => ("Demo-Modus beenden?",
                "Die Demo-Daten werden gelöscht, mit allem, was du darin eingegeben hast. Danach siehst du wieder "
                + "deine echten Daten.",
                "Beenden"),
            _ => ("Demo-Daten zurücksetzen?",
                "Die Beispiele werden neu angelegt. Was du in der Demo eingegeben hast, geht verloren. Deine echten "
                + "Daten sind davon nicht betroffen.",
                "Zurücksetzen"),
        };
        Frage(titel, text, ja, () => OhneVorgang(() => SchalteDemo?.Invoke(schritt)));
    });

    [RelayCommand]
    private void BeendeDemo() => FrageDemo(Demoschritt.Beenden);

    public void FrageLoeschen(AnlageModell anlage) => Frage(
        $"«{anlage.Name}» löschen?",
        "Eckdaten, Fortschritt, abgetippte Werte, Fotos und Verlauf dieser Anlage werden gelöscht. " +
        "Das lässt sich nicht rückgängig machen. " + BleibtNochStehen,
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
        new Pdfansicht(Dienste).Raeume();
        Backup.Dispose();
        Dienste.Dispose();
    }

    // Löschen oder Wiederherstellen nähme der laufenden Arbeit den Eintrag im Änderungsbuch weg.
    internal void OhneVorgang(Action aktion)
    {
        if (Vorgang is null)
        {
            Versuche(aktion);
        }
        else
        {
            Meldung = "Eine Änderung am Wechselrichter läuft noch. Warte, bis ihr Ergebnis da ist.";
        }
    }

    private void Loesche(Guid id) => OhneVorgang(() =>
    {
        var rest = LoescheDateien(Dienste.Anlagen.Loesche(id));
        Vergiss(id);
        ZeigeBereich(BereichId.Anlagen);
        Meldung = rest is null ? null : $"Die Anlage ist gelöscht. {rest}";
    });

    // Die Datenbank kommt zuerst: Scheitert sie, sind noch alle Fotos da. Was von den Dateien bleibt, nennt der Text.
    private string? LoescheDateien(IReadOnlyList<string> fotos)
    {
        string? rest = null;
        try
        {
            Dienste.Fotos.LoescheDateien(fotos);
        }
        catch (FotoFehler e)
        {
            rest = e.Message;
        }

        return new Pdfansicht(Dienste).Raeume() ? rest
            : string.Join(" ", new[] { rest, Pdfansicht.NochOffen }.OfType<string>());
    }

    private void Vergiss(Guid anlageId)
    {
        new Nachpruefung(Dienste.Einstellungen).Vergiss(anlageId);
        Dienste.Eckdatenwechsel.Vergiss(anlageId);
        Dienste.Entscheide.Vergiss(anlageId);
        Dienste.Vorgesehen.Vergiss(anlageId);
    }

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
        var bereich = _bereiche.First(b => b.Id == id);
        ZeigeInhalt(() => bereich.ImDemo || !IstDemo ? bereich.Modell(this) : new DemosperreModell(this, bereich.Name));
        Markiere(Bereiche, id);
    }

    private void ZeigeKunde(Guid id, bool bearbeiten = false) => ZeigeSeite(() =>
        Kunden.FirstOrDefault(k => k.Id == id) is { } kunde
            ? new KundeModell(this, kunde, bearbeiten)
            : throw new KundeUnbekannt("Diesen Kunden gibt es nicht mehr."));

    // Seiten unter «Kunden», die keinen eigenen Knopf in der Kopfzeile haben.
    private void ZeigeSeite(Func<object> baue) => Versuche(() =>
    {
        LadeAnlagen();
        Gewaehlt = null;
        Reiter = [];
        Markiere(Bereiche, BereichId.Anlagen);
        ZeigeInhalt(baue);
    });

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

    private void LadeAnlagen()
    {
        Kunden = Dienste.Kunden.Alle();
        var zuordnung = Dienste.Kunden.Zuordnung();
        Anlagen =
        [
            .. Dienste.Anlagen.Alle().Select(a =>
            {
                var schritte = Auswahl.Schritte(Dienste.Modul, a.Eckdaten);
                var staende = Dienste.Anlagen.Schritte(a.Id);
                var kunde = zuordnung.TryGetValue(a.Id, out var id) ? Kunden.FirstOrDefault(k => k.Id == id) : null;
                return new Anlagenzeile(this, a, kunde, schritte, staende, new Nachpruefung(Dienste.Einstellungen)
                    .Betroffen(a.Id, schritte, Auswahl.Berechne(Dienste.Modul, a.Eckdaten), staende));
            }),
        ];
    }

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
