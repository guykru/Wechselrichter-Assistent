using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App;

public partial class Hauptfenster : Window
{
    private readonly Func<object>? _starte;

    // Bleibt die App über Mitternacht offen, wird die nächste Sicherung fällig.
    private readonly DispatcherTimer _minute = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool _trotzdemSchliessen;
    private bool _stelltWiederHer;

    // Für den Designer.
    public Hauptfenster() => AvaloniaXamlLoader.Load(this);

    /// <param name="starte">Liefert ein HauptModell oder ein StartfehlerModell, auch beim zweiten Versuch.</param>
    public Hauptfenster(Func<object> starte)
        : this()
    {
        _starte = starte;
        _minute.Tick += (_, _) => (DataContext as HauptModell)?.Backup.Pruefe();
        Starte();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _minute.Start();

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
        if (_stelltWiederHer && e.CloseReason != WindowCloseReason.OSShutdown)
        {
            e.Cancel = true;
        }
        else if (DataContext is HauptModell { Ungespeichert: { } grund } haupt && !_trotzdemSchliessen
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
        (DataContext as IDisposable)?.Dispose();
        base.OnClosed(e);
    }

    private void Starte()
    {
        DataContext = _starte!();
        if (DataContext is HauptModell haupt)
        {
            haupt.Dialoge ??= new Dateidialoge(this);
            haupt.StelleWiederHer = (datei, passwort) => _ = StelleWiederHer(haupt, datei, passwort);
            haupt.Backup.Pruefe();
        }

        Content = DataContext is HauptModell
            ? new HauptAnsicht()
            : new StartfehlerAnsicht { NochmalsVersuchen = Starte, Beenden = Close };
    }

    // Schliesst alles, tauscht die Daten und öffnet neu. Scheitert es, gehen die bisherigen Daten wieder auf.
    private async Task StelleWiederHer(HauptModell haupt, string datei, string passwort)
    {
        if (_stelltWiederHer)
        {
            return;
        }

        _stelltWiederHer = true;
        var ordner = haupt.Dienste.Datenordner;
        var uhr = haupt.Dienste.Uhr;
        Content = new WartenAnsicht();
        string? fehler = null;
        try
        {
            while (haupt.Backup.Laeuft)
            {
                await haupt.Backup.WarteAuf();
            }

            DataContext = null;
            haupt.Dispose();
            await Task.Run(() =>
            {
                // SQLite gibt die Datei erst frei, wenn auch vergessene Abfragen aufgeräumt sind.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                new Wiederherstellung(uhr).StelleWiederHer(datei, passwort, ordner);
            });
        }
        // Jede Ausnahme muss hier enden, sonst bliebe die App auf der Warteseite stehen.
        catch (Exception e)
        {
            fehler = $"Die Sicherung wurde nicht wiederhergestellt. {e.Message}";
        }

        _stelltWiederHer = false;
        Starte();
        if (DataContext is HauptModell neu)
        {
            if (fehler is null)
            {
                neu.MeldeErfolg("Die Sicherung ist wiederhergestellt. Der vorherige Stand liegt als Kopie im " +
                    $"Datenordner unter «vor-wiederherstellung»: {ordner}");
            }
            else
            {
                neu.Meldung = fehler;
            }
        }
        else if (fehler is not null && DataContext is StartfehlerModell startfehler)
        {
            DataContext = startfehler with { Einzelheiten = $"{fehler}\n{startfehler.Einzelheiten}" };
        }
    }
}
