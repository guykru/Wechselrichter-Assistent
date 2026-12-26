using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Ansichten;

public partial class EinrichtungAnsicht : UserControl
{
    private EinrichtungModell? _modell;
    private bool _eingabeGehalten;

    public EinrichtungAnsicht()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, BeiZiehen);
        AddHandler(DragDrop.DropEvent, BeiAblegen);
        foreach (var knopf in new[] { Bestaetigen, Spaeter })
        {
            knopf.AddHandler(PointerPressedEvent, UebergeheDoppelklick, RoutingStrategies.Tunnel);
            knopf.AddHandler(KeyDownEvent, UebergeheWiederholung, RoutingStrategies.Tunnel);
            knopf.AddHandler(KeyUpEvent, BeiLoslassen, RoutingStrategies.Tunnel);
            knopf.LostFocus += (_, _) => _eingabeGehalten = false;
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_modell is not null)
        {
            _modell.PropertyChanged -= BeiAenderung;
        }

        _modell = DataContext as EinrichtungModell;
        if (_modell is not null)
        {
            _modell.PropertyChanged += BeiAenderung;
        }
    }

    // Auf einem kleinen Fenster steht «Eingestellt» weit unten. Der nächste Schritt beginnt wieder oben.
    private void BeiAenderung(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EinrichtungModell.Aktuell))
        {
            this.FindAncestorOfType<ScrollViewer>()?.ScrollToHome();
        }
    }

    // Der zweite Klick träfe schon den nächsten Schritt und würde ihn ungesehen bestätigen.
    private static void UebergeheDoppelklick(object? sender, PointerPressedEventArgs e) => e.Handled = e.ClickCount > 1;

    // Gehalten meldet sich die Eingabetaste immer wieder, und jedes Mal wäre es ein weiterer Schritt.
    private void UebergeheWiederholung(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = _eingabeGehalten;
            _eingabeGehalten = true;
        }
    }

    private void BeiLoslassen(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _eingabeGehalten = false;
        }
    }

    private static void BeiZiehen(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void BeiAblegen(object? sender, DragEventArgs e)
    {
        if (_modell?.Aktuell.Fotos is not { } fotos)
        {
            return;
        }

        try
        {
            if (e.DataTransfer.TryGetFiles() is { } dateien)
            {
                e.Handled = true;
                // Uebernimm fängt seine Fehler selbst und zeigt sie beim Schritt.
                _ = fotos.Uebernimm(Dateidialoge.Pfade(dateien));
            }
        }
        // Was ein anderes Programm beim Ziehen liefert, soll die App nicht beenden.
        catch (Exception fehler)
        {
            fotos.MeldeFehler($"Die Fotos lassen sich nicht übernehmen: {fehler.Message}");
        }
    }
}
