using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

// Eine Datenbank in einem eigenen Ordner und das HauptModell dazu. Mit Zeige() auch ein Fenster.
public sealed class Testumgebung : IDisposable
{
    public static readonly Eckdaten Zwoelf = new("lv-12", "lv-5", 4, 9600, 0.92m, false, false);

    private readonly string _ordner = Directory.CreateTempSubdirectory("wr-app-").FullName;

    private readonly TimeProvider? _uhr;
    private readonly IPasswortTresor _tresor;

    public Testumgebung(bool mitEinrichtung = false, TimeProvider? uhr = null, IPasswortTresor? tresor = null)
    {
        _uhr = uhr;
        // Nie der echte Tresor von Windows, sonst hinge ein Test am anderen.
        _tresor = tresor ?? new Testtresor();
        Register = Registrierung.Standard();
        if (mitEinrichtung)
        {
            Register.Reiter<Platzhalter, TextBlock>(ReiterId.Einrichtung, "Einrichtung", 20,
                (_, _) => new Platzhalter(), a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true });
        }

        Haupt = Starte();
    }

    public Ansichtsregister Register { get; }

    public string Pfad => Path.Combine(_ordner, "daten.db");

    public string Ordner => _ordner;

    public HauptModell Haupt { get; private set; }

    public AnlagenSpeicher Speicher => Haupt.Dienste.Anlagen;

    public Window? Fenster { get; private set; }

    public Anlage Lege(Eckdaten? eckdaten = null, string name = "Haus Beispiel", Anlagenart art = Anlagenart.Neu,
        string ort = "Meilen", int erledigt = 0)
    {
        var anlage = new Anlage(Guid.NewGuid(), name, ort, art, eckdaten ?? Zwoelf, "", "", "",
            Haupt.Dienste.Jetzt);
        Speicher.Speichere(anlage);
        foreach (var schritt in new DeyeModul().Schritte(anlage.Eckdaten).Take(erledigt))
        {
            Speicher.SetzeSchritt(anlage.Id, schritt.Id, Schrittstand.Erledigt);
        }

        return anlage;
    }

    public AnlageModell Oeffne(Anlage anlage)
    {
        Haupt.OeffneAnlage(anlage.Id);
        return Haupt.Gewaehlt!;
    }

    private HauptModell Starte() =>
        Anwendungsstart.Starte(Pfad, Register, uhr: _uhr, tresor: _ => _tresor) switch
        {
            HauptModell haupt => haupt,
            var fehler => throw new InvalidOperationException(fehler.ToString()),
        };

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

    public sealed class Platzhalter;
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
