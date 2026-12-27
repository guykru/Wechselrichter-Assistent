using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;

namespace WrAssistent.App;

public partial class Hauptfenster : Window
{
    private readonly Func<object>? _starte;

    // Bleibt die App über Mitternacht offen, wird die nächste Sicherung fällig.
    private readonly DispatcherTimer _minute = new() { Interval = TimeSpan.FromMinutes(1) };

    // Was seit dem Backup dazukam, soll der Kopfzeile auch ohne Seitenwechsel gleich anzusehen sein.
    private readonly DispatcherTimer _vergleich = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _trotzdemSchliessen;

    // Die Daten werden gerade getauscht: beim Wiederherstellen und beim Wechsel in die Demo und zurück.
    private bool _tauscht;

    // Gilt ein Backup-Passwort nur für diese Sitzung, soll es die Demo überstehen.
    private string? _echtesPasswort;

    // Für den Designer.
    public Hauptfenster() => InitializeComponent();

    /// <param name="starte">Liefert ein HauptModell oder ein StartfehlerModell, auch beim zweiten Versuch.</param>
    public Hauptfenster(Func<object> starte)
        : this()
    {
        _starte = starte;
        _minute.Tick += (_, _) =>
        {
            (DataContext as HauptModell)?.Backup.Pruefe();
            (DataContext as HauptModell)?.Backup.Vergleiche();
        };
        _vergleich.Tick += (_, _) => (DataContext as HauptModell)?.Backup.VergleicheDaten(nurWennFrei: true);
        Starte();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _minute.Start();
        _vergleich.Start();

        // Auf einem kleinen oder stark vergrösserten Bildschirm wäre das Fenster grösser als der Platz.
        if (Screens.ScreenFromWindow(this) is not { } schirm)
        {
            return;
        }

        var breite = schirm.WorkingArea.Width / schirm.Scaling;
        var hoehe = schirm.WorkingArea.Height / schirm.Scaling;
        if (breite < Width || hoehe < Height)
        {
            Width = Math.Min(Width, breite);
            Height = Math.Min(Height, hoehe);
            Position = schirm.WorkingArea.Position;
            WindowState = WindowState.Maximized;
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        (DataContext as HauptModell)?.UebernimmEingaben();

        // Fährt Windows herunter, hält die App nichts auf. Ein unterbrochener Tausch läuft beim nächsten Start fertig.
        if (_tauscht && e.CloseReason != WindowCloseReason.OSShutdown)
        {
            e.Cancel = true;
        }
        else if (DataContext is HauptModell { Schliessgrund: { } grund } haupt && !_trotzdemSchliessen
            && e.CloseReason != WindowCloseReason.OSShutdown)
        {
            e.Cancel = true;
            haupt.Frage("App trotzdem schliessen?", grund, "Trotzdem schliessen",
                () =>
                {
                    _trotzdemSchliessen = true;
                    Close();
                },
                "Zurück zur Eingabe");
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _minute.Stop();
        _vergleich.Stop();
        (DataContext as IDisposable)?.Dispose();
        base.OnClosed(e);
    }

    private void Starte()
    {
        DataContext = _starte!();
        // Auf der Fehlerseite gilt, was vorher galt.
        if (DataContext is HauptModell haupt)
        {
            RichteEin(haupt.Laptop);
            haupt.Dialoge ??= new Dateidialoge(this);
            haupt.Schliesse ??= Close;
            haupt.StelleWiederHer = (datei, passwort, fehlendeFotos) =>
                _ = StelleWiederHer(haupt, haupt.Dienste.Datenordner, haupt.Dienste.Uhr, datei, passwort, fehlendeFotos);
            haupt.SchalteDemo = schritt => _ = SchalteDemo(haupt, schritt);
            haupt.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(HauptModell.Inhalt) && haupt == DataContext)
                {
                    haupt.Backup.VergleicheDaten();
                }
                else if (e.PropertyName == nameof(HauptModell.Laptop) && haupt == DataContext)
                {
                    RichteEin(haupt.Laptop);
                }
            };
            haupt.Meldung ??= Wiederherstellung.Aufraeumrest(haupt.Dienste.Datenordner);
            haupt.Backup.Vergleiche();
            haupt.Backup.Pruefe();
            _ = haupt.Schutz.Pruefe();
        }

        if (DataContext is StartfehlerModell { Rettung: { } rettung })
        {
            rettung.Dialoge ??= new Dateidialoge(this);
            rettung.StelleWiederHer = (datei, passwort, fehlendeFotos) =>
                _ = StelleWiederHer(null, rettung.Datenordner, rettung.Zeitgeber, datei, passwort, fehlendeFotos);
        }

        Rahmen.Child = DataContext is HauptModell
            ? new HauptAnsicht()
            : new StartfehlerAnsicht { NochmalsVersuchen = Starte, Beenden = Close };
    }

    private void RichteEin(Laptopwerte laptop)
    {
        RequestedThemeVariant = laptop.Dunkel ? ThemeVariant.Dark : ThemeVariant.Light;
        Rahmen.LayoutTransform = laptop.Faktor == 1 ? null : new ScaleTransform(laptop.Faktor, laptop.Faktor);
    }

    // Schliesst alles, tauscht die Daten und öffnet neu. Scheitert es, gehen die bisherigen Daten wieder auf.
    // Ohne HauptModell kommt der Aufruf von der Fehlerseite, dann ist nichts zu schliessen.
    private async Task StelleWiederHer(HauptModell? haupt, string ordner, TimeProvider uhr, string datei, string passwort,
        int fehlendeFotos)
    {
        if (_tauscht)
        {
            return;
        }

        var backupPasswort = haupt?.Backup.Passwort;
        // Welcher Stand danach gilt, sagt die Meldung selbst: Ein stecken gebliebener Tausch kann noch gelingen.
        var fehler = await Tausche(haupt, new WartenAnsicht(),
                () => new Wiederherstellung(uhr).StelleWiederHer(datei, passwort, ordner)) is { } e
            ? $"Beim Wiederherstellen gab es einen Fehler. {e.Message}"
            : null;
        if (DataContext is HauptModell neu)
        {
            var rest = neu.Meldung is { } m ? $" {m}" : "";
            var erfolg = "Die Sicherung ist wiederhergestellt. Der vorherige Stand liegt als Kopie im " +
                $"Datenordner unter «vor-wiederherstellung»: {ordner}.{SicherungModell.NenneFehlendeFotos(fehlendeFotos)}";
            if (fehler is null && rest.Length == 0 && fehlendeFotos == 0)
            {
                neu.MeldeErfolg(erfolg);
            }
            else
            {
                neu.Meldung = (fehler ?? erfolg) + rest;
            }

            neu.Backup.UebernimmSitzung(backupPasswort);
            neu.Backup.Pruefe();
        }
        else if (fehler is not null && DataContext is StartfehlerModell startfehler)
        {
            DataContext = startfehler with { Einzelheiten = $"{fehler}\n{startfehler.Einzelheiten}" };
        }
    }

    private async Task SchalteDemo(HauptModell haupt, Demoschritt schritt)
    {
        if (_tauscht)
        {
            return;
        }

        var dienste = haupt.Dienste;
        var demo = dienste.Demo;
        if (!haupt.IstDemo)
        {
            _echtesPasswort = haupt.Backup.Passwort;
        }

        var ein = schritt != Demoschritt.Beenden;
        var fehler = await Tausche(haupt, new WartenAnsicht(ein ? "Demo wird vorbereitet" : "Demo wird beendet",
            "Das dauert nur einen Moment."), ein ? () => demo.Baue(p => Demodaten.LegeAn(p, dienste.Modul, dienste.Uhr))
            : demo.Beende);
        if (DataContext is not HauptModell neu)
        {
            return;
        }

        if (!neu.IstDemo)
        {
            neu.Backup.UebernimmSitzung(_echtesPasswort);
            neu.Backup.Pruefe();
        }

        if (fehler is not null)
        {
            var was = schritt switch
            {
                Demoschritt.Einschalten => "Der Demo-Modus liess sich nicht einschalten",
                Demoschritt.Beenden => "Der Demo-Modus liess sich nicht beenden",
                _ => "Die Demo-Daten liessen sich nicht zurücksetzen",
            };
            neu.Meldung = $"{was}. Deine echten Daten sind unverändert. {fehler.Message}";
        }
        else if (neu.Meldung is null)
        {
            neu.MeldeErfolg(schritt switch
            {
                Demoschritt.Einschalten => "Der Demo-Modus ist eingeschaltet. Zum Ausprobieren liegen drei erfundene Kunden bereit.",
                Demoschritt.Beenden => "Der Demo-Modus ist beendet. Du siehst wieder deine echten Daten.",
                _ => "Die Demo-Daten sind neu angelegt.",
            });
        }
    }

    /// <summary>Schliesst die Daten, lässt die Arbeit laufen und startet neu. Der Aufrufer prüft vorher <see cref="_tauscht"/>.</summary>
    private async Task<Exception?> Tausche(HauptModell? haupt, WartenAnsicht warten, Action arbeit)
    {
        _tauscht = true;
        Rahmen.Child = warten;
        Exception? fehler = null;
        try
        {
            while (haupt is { Backup.Laeuft: true })
            {
                await haupt.Backup.WarteAuf();
            }

            DataContext = null;
            haupt?.Dispose();
            await Task.Run(() =>
            {
                // SQLite gibt die Datei erst frei, wenn auch vergessene Abfragen aufgeräumt sind.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                arbeit();
            });
        }
        // Jede Ausnahme muss hier enden, sonst bliebe die App auf der Warteseite stehen.
        catch (Exception e)
        {
            fehler = e;
        }

        _tauscht = false;
        Starte();
        return fehler;
    }
}
