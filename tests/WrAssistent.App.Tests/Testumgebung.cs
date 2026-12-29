using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Cloud;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;
using WrAssistent.Update;

namespace WrAssistent.App.Tests;

// Eine Datenbank in einem eigenen Ordner und das HauptModell dazu. Mit Zeige() auch ein Fenster.
public sealed class Testumgebung : IDisposable
{
    public static readonly Eckdaten Zwoelf = new("lv-12", "lv-5", 4, 9600, 0.92m, false, false);

    private readonly string _ordner = Directory.CreateTempSubdirectory("wr-app-").FullName;

    private readonly TimeProvider? _uhr;
    private readonly IPasswortTresor _tresor;
    private readonly IFestplattenschutz _schutz;
    private readonly IPasswortTresor _geraetetresor;

    /// <param name="mitEinrichtung">Falsch: nur Startseite und Eckdaten, wie in einer App ohne diese Reiter.</param>
    public Testumgebung(bool mitEinrichtung = true, TimeProvider? uhr = null, IPasswortTresor? tresor = null,
        Geraetezugang? zugang = null, IFestplattenschutz? schutz = null, Testupdates? updates = null,
        IPasswortTresor? geraetetresor = null, params Testcloud[] cloud)
    {
        Updates = updates ?? new Testupdates();
        Cloud = cloud.Length > 0 ? cloud : [new Testcloud(Cloudanbieter.Deye), new Testcloud(Cloudanbieter.Solarman)];
        _uhr = uhr;
        // Nie der echte Tresor von Windows, sonst hinge ein Test am anderen.
        _tresor = tresor ?? new Testtresor();
        _geraetetresor = geraetetresor ?? new Testtresor();
        // Auch nicht der echte Zustand der Festplatte, auf der die Tests laufen.
        _schutz = schutz ?? new Testschutz(Plattenschutz.Geschuetzt);
        Register = mitEinrichtung
            ? Registrierung.Standard(zugang, Updates, Cloud)
            : new Ansichtsregister()
                .Bereich<StartModell, StartAnsicht>(BereichId.Anlagen, "Kunden", 10, h => new StartModell(h))
                .Seite<KundeModell, KundeAnsicht>()
                .Seite<NeueAnlageModell, NeueAnlageAnsicht>()
                .Reiter<AnlageModell, AnlageAnsicht>(ReiterId.Anlage, "Anlage", 10, (_, a) => a);
        Haupt = Starte();
    }

    public Ansichtsregister Register { get; }

    public Testupdates Updates { get; }

    public IReadOnlyList<Testcloud> Cloud { get; }

    /// <summary>Den Bereich «Update» hat nur die normale App.</summary>
    public bool HatUpdate => Haupt.Bereiche.Any(b => b.Id == BereichId.Update);

    public string Ordner => _ordner;

    public string Pfad => Path.Combine(_ordner, "daten.db");

    public HauptModell Haupt { get; private set; }

    public AnlagenSpeicher Speicher => Haupt.Dienste.Anlagen;

    public Window? Fenster { get; private set; }

    public Anlage Lege(Eckdaten? eckdaten = null, string name = "Haus Beispiel", Anlagenart art = Anlagenart.Neu,
        string ort = "Meilen", int erledigt = 0, Kunde? kunde = null)
    {
        var anlage = new Anlage(Guid.NewGuid(), name, ort, art, eckdaten ?? Zwoelf, "", "", "",
            Haupt.Dienste.Jetzt);
        Speicher.Speichere(anlage);
        foreach (var schritt in new DeyeModul().Schritte(anlage.Eckdaten).Take(erledigt))
        {
            Speicher.SetzeSchritt(anlage.Id, schritt.Id, Schrittstand.Erledigt);
        }

        if (kunde is not null)
        {
            Haupt.Dienste.Kunden.OrdneZu(anlage.Id, kunde.Id);
        }

        return anlage;
    }

    public Kunde LegeKunde(string name = "Familie Beispiel", string adresse = "Musterweg 1, 8706 Meilen")
    {
        var kunde = new Kunde(Guid.NewGuid(), name, adresse, "000 000 00 01", "", "");
        Haupt.Dienste.Kunden.Speichere(kunde);
        return kunde;
    }

    // Wie von Hand: «Neue Anlage», neuer Kunde, leer beginnen.
    public void LegeNeue(bool bestand = false)
    {
        if (bestand)
        {
            Haupt.BestehendePruefen();
        }
        else
        {
            Haupt.NeueAnlage();
        }

        var neu = (NeueAnlageModell)Haupt.Inhalt!;
        neu.Kunde = neu.Kunden.Single(k => k.Id is null);
        neu.NeuerName = "Familie Beispiel";
        neu.AnlegenCommand.Execute(null);
    }

    public AnlageModell Oeffne(Anlage anlage)
    {
        Haupt.OeffneAnlage(anlage.Id);
        return Haupt.Gewaehlt!;
    }

    // Nach dem Wiederherstellen hat das Fenster ein neues Modell.
    public void Uebernimm() => Haupt = (HauptModell)Fenster!.DataContext!;

    // Wie ein Neustart der App auf derselben Datenbank.
    public void StarteNeu()
    {
        Fenster?.Close();
        Fenster = null;
        Haupt.Dispose();
        Haupt = Starte();
    }

    // Startet die App nicht, soll der Test sagen, warum.
    private HauptModell Starte() => Anwendungsstart.Starte(Pfad, Register, uhr: _uhr, tresor: _ => _tresor, schutz: _schutz,
        geraetetresor: _ => _geraetetresor) switch
    {
        HauptModell haupt => haupt,
        StartfehlerModell fehler => throw new InvalidOperationException($"{fehler.Titel}: {fehler.Text} {fehler.Einzelheiten}"),
        var anderes => throw new InvalidOperationException($"Unerwartet: {anderes}"),
    };

    public Window Zeige(double breite = 1360, double hoehe = 900)
    {
        var gezeigt = false;
        Fenster = new Hauptfenster(() =>
        {
            // Beim ersten Mal das schon offene Modell, danach ein echter Neustart auf derselben Datenbank.
            var haupt = gezeigt ? Starte() : Haupt;
            gezeigt = true;
            return haupt;
        }) { Width = breite, Height = hoehe };
        Fenster.Show();
        Ruhe();
        return Fenster;
    }

    public static void Ruhe() => Dispatcher.UIThread.RunJobs();

    public void Dispose()
    {
        Fenster?.Close();
        Haupt.Dispose();
        Directory.Delete(_ordner, recursive: true);
    }
}

public sealed class Testschutz(Plattenschutz schutz) : IFestplattenschutz
{
    public Plattenschutz Lies(string ordner) => schutz;
}

// Nie das echte Netz. Alle Angaben sind erfunden.
public sealed class Testcloud(Cloudanbieter anbieter) : ICloudzugang
{
    public static readonly Cloudfirma Firma = new(963, "Muster Solar AG");

    public Cloudanbieter Anbieter { get; } = anbieter;

    public IReadOnlyList<Cloudfirma> Firmen { get; set; } = [];

    public List<Cloudanlage> Bestand { get; } = [];

    /// <summary>Seriennummern je Anlage.</summary>
    public Dictionary<long, string[]> Geraete { get; } = [];

    /// <summary>Läuft vor jeder Antwort, auch um zu scheitern oder zu warten.</summary>
    public Func<string, CancellationToken, Task> Vorher { get; set; } = (_, _) => Task.CompletedTask;

    public List<string> Aufrufe { get; } = [];

    public Cloudanmeldung? Anmeldung { get; private set; }

    public async Task<Cloudantwort> MeldeAn(Cloudanmeldung anmeldung, Cloudfirma? firma, CancellationToken ende)
    {
        await Rufe("MeldeAn", ende);
        Anmeldung = anmeldung;
        return firma is null && Firmen.Count > 1 ? new Cloudantwort(null, Firmen)
            : new Cloudantwort(new Cloudsitzung("token", DateTimeOffset.MaxValue, firma ?? Firma, 7), []);
    }

    public async Task<IReadOnlyList<Cloudanlage>> Anlagen(Cloudsitzung sitzung, CancellationToken ende)
    {
        await Rufe("Anlagen", ende);
        return [.. Bestand];
    }

    public async Task<IReadOnlyList<string>> Wechselrichter(Cloudsitzung sitzung, long anlageId, CancellationToken ende)
    {
        await Rufe($"Wechselrichter {anlageId}", ende);
        return Geraete.GetValueOrDefault(anlageId, []);
    }

    private Task Rufe(string was, CancellationToken ende)
    {
        Aufrufe.Add(was);
        return Vorher(was, ende);
    }
}

// Nie das echte Netz und nie ein echtes Setup.
public sealed class Testupdates : IUpdates
{
    public static readonly Updateangebot Neu = new(new Version(9, 8, 7), new Uri("https://github.com/x"), "", 38_118_821);

    public Func<Task<Updateangebot?>> Antwort { get; set; } = () => Task.FromResult<Updateangebot?>(Neu);

    public Func<IProgress<double>, CancellationToken, Task> Laden { get; set; } = (_, _) => Task.CompletedTask;

    public bool KannInstallieren { get; set; } = true;

    public Exception? Startfehler { get; set; }

    public int Gesucht { get; private set; }

    public int Gestartet { get; private set; }

    public int Freigegeben { get; private set; }

    public Task<Updateangebot?> Suche(CancellationToken ende)
    {
        Gesucht++;
        return Antwort();
    }

    public async Task<Updatedatei> Lade(Updateangebot angebot, IProgress<double> fortschritt, CancellationToken ende)
    {
        await Laden(fortschritt, ende);
        return new Updatedatei("setup.exe", new Freigabe(() => Freigegeben++));
    }

    public Task Starte(Updatedatei datei)
    {
        if (Startfehler is { } e)
        {
            return Task.FromException(e);
        }

        Gestartet++;
        return Task.CompletedTask;
    }

    private sealed class Freigabe(Action melde) : IDisposable
    {
        public void Dispose() => melde();
    }
}

public static class Suche
{
    // Nur was auch zu sehen ist: Versteckte Teile einer Seite zählen nicht.
    public static IEnumerable<T> Sichtbar<T>(this Visual wurzel)
        where T : Visual => wurzel.GetVisualDescendants().OfType<T>().Where(v => v.IsEffectivelyVisible);

    public static IReadOnlyList<string> Texte(this Visual wurzel) =>
        [.. wurzel.Sichtbar<TextBlock>().Select(t => (t.Inlines is { Count: > 0 } teile ? teile.Text : t.Text) ?? "").Select(t => t.Replace('\u00a0', ' ')).Where(t => t.Length > 0)];

    public static T Finde<T>(this Visual wurzel, string name)
        where T : Control => wurzel.Sichtbar<T>().Single(c => c.Name == name);

    public static Button Knopf(this Visual wurzel, string text) =>
        wurzel.Sichtbar<Button>().Single(k => k.Content as string == text);
}
