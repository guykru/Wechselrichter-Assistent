using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using WrAssistent.App.Ansichten;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App;

public partial class Hauptfenster : Window
{
    private readonly Func<object>? _starte;
    private bool _trotzdemSchliessen;

    // Für den Designer.
    public Hauptfenster() => AvaloniaXamlLoader.Load(this);

    /// <param name="starte">Liefert ein HauptModell oder ein StartfehlerModell, auch beim zweiten Versuch.</param>
    public Hauptfenster(Func<object> starte)
        : this()
    {
        _starte = starte;
        Starte();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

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
        // Fährt Windows herunter, hält die App nichts auf.
        if (DataContext is HauptModell { Ungespeichert: { } grund } haupt && !_trotzdemSchliessen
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
        (DataContext as IDisposable)?.Dispose();
        base.OnClosed(e);
    }

    private void Starte()
    {
        DataContext = _starte!();
        if (DataContext is HauptModell haupt)
        {
            haupt.Dialoge ??= new Dateidialoge(this);
        }

        Content = DataContext is HauptModell
            ? new HauptAnsicht()
            : new StartfehlerAnsicht { NochmalsVersuchen = Starte, Beenden = Close };
    }
}
