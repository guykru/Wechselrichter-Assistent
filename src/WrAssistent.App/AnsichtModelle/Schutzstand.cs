using CommunityToolkit.Mvvm.ComponentModel;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Der Zustand der Festplatte für Startseite und Datenschutz, im Hintergrund nachgesehen.</summary>
public sealed partial class Schutzstand(IFestplattenschutz quelle, string ordner) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mahnt))]
    public partial Plattenschutz Stand { get; private set; }

    /// <summary>Falsch, bis Windows zum ersten Mal geantwortet hat.</summary>
    [ObservableProperty]
    public partial bool Geprueft { get; private set; }

    /// <summary>Die Kundendaten sind sicher ungeschützt. «Unbekannt» mahnt nicht, das steht unter «Datenschutz».</summary>
    public bool Mahnt => Stand is Plattenschutz.NichtVerschluesselt or Plattenschutz.Ausgesetzt;

    public async Task Pruefe()
    {
        Stand = await Task.Run(() => quelle.Lies(ordner));
        Geprueft = true;
    }
}
