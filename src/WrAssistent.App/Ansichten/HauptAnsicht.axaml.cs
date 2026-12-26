using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Ansichten;

public partial class HauptAnsicht : UserControl
{
    private HauptModell? _haupt;
    private IInputElement? _vorDerFrage;

    public HauptAnsicht()
    {
        InitializeComponent();
        AddHandler(LostFocusEvent, (_, e) =>
        {
            if (e.Source is TextBox)
            {
                _haupt?.UebernimmEingaben();
            }
        });
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e is { Key: Key.Enter, Source: TextBox { AcceptsReturn: false } })
            {
                _haupt?.UebernimmEingaben();
            }
        });

        // Ein Klick auf eine leere Stelle nimmt dem Feld den Fokus nicht, gemeint ist trotzdem «fertig».
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox feld
                && e.Source is Visual ziel && ziel != feld && !feld.IsVisualAncestorOf(ziel))
            {
                _haupt?.UebernimmEingaben();
            }
        }, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_haupt is not null)
        {
            _haupt.PropertyChanged -= BeiAenderung;
        }

        _haupt = DataContext as HauptModell;
        Seite.DataTemplates.Clear();
        if (_haupt is not null)
        {
            Seite.DataTemplates.AddRange(_haupt.Register.Vorlagen);
            _haupt.PropertyChanged += BeiAenderung;
        }
    }

    private void BeiAenderung(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(HauptModell.Inhalt) or nameof(HauptModell.Meldung):
                Rolle.ScrollToHome();
                break;
            case nameof(HauptModell.Rueckfrage) when _haupt!.Rueckfrage is not null:
                _vorDerFrage = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
                // Erst nach dem Layout ist der Knopf sichtbar und nimmt den Fokus an.
                Dispatcher.UIThread.Post(() => Nein.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
                break;
            case nameof(HauptModell.Rueckfrage):
                var vorher = _vorDerFrage;
                _vorDerFrage = null;
                Dispatcher.UIThread.Post(() => vorher?.Focus(), DispatcherPriority.Loaded);
                break;
        }
    }
}
