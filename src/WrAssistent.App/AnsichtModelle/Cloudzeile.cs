using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Cloud;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Anlage aus der Cloud, mit ihren letzten Werten und der Wahl, zu wem sie kommt.</summary>
public sealed partial class Cloudzeile : ObservableObject
{
    private readonly Action _geaendert;

    /// <param name="oeffne">Null, solange die Anlage nicht in der App ist.</param>
    /// <param name="kunden">Zuerst «Neuer Kunde», dann die Kunden der App.</param>
    public Cloudzeile(Cloudanlage anlage, TimeZoneInfo zone, IRelayCommand? oeffne, IReadOnlyList<Kundenwahl> kunden,
        Action geaendert)
    {
        _geaendert = geaendert;
        Anlage = anlage;
        OeffneCommand = oeffne;
        Kunden = kunden;
        KundenName = anlage.Eigentuemer.Length > 0 ? anlage.Eigentuemer : anlage.Name;
        // Bei zwei Kunden mit diesem Namen weiss die App nicht, welcher es ist.
        var gleiche = kunden.Where(k => k.Id is not null
            && k.Name.Trim().Equals(KundenName, StringComparison.CurrentCultureIgnoreCase)).Take(2).ToList();
        Kunde = gleiche.Count == 1 ? gleiche[0] : kunden[0];
        Stand = anlage.Stand is { } s
            ? $"Stand {TimeZoneInfo.ConvertTime(s, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)}" : "";
    }

    public Cloudanlage Anlage { get; }

    public string Name => Anlage.Name;

    public string Text => string.Join(", ", new[]
    {
        Anlage.Eigentuemer == Anlage.Name ? "" : Anlage.Eigentuemer, Anlage.Adresse, Anlage.Telefon,
    }.Where(t => t.Length > 0));

    public string Werte => string.Join(", ", new[]
    {
        Anlage.Solarleistung is { } w ? $"Solar {w.ToString("0", CultureInfo.InvariantCulture)} W" : "",
        Anlage.Ladestand is { } l ? $"Batterie {l.ToString("0", CultureInfo.InvariantCulture)} %" : "",
    }.Where(t => t.Length > 0));

    public string Zustand => Anlage.Zustand switch
    {
        Cloudzustand.Verbunden => "Verbunden",
        Cloudzustand.TeilweiseOffline => "Teilweise offline",
        Cloudzustand.Offline => "Offline",
        Cloudzustand.OhneGeraet => "Kein Gerät",
        _ => "Zustand unbekannt",
    };

    public string Stand { get; }

    public IRelayCommand? OeffneCommand { get; }

    public bool IstInApp => OeffneCommand is not null;

    public string OeffnenName => $"{Name} öffnen";

    public string WahlName => $"{Name} übernehmen";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtName))]
    public partial bool Gewaehlt { get; set; }

    public IReadOnlyList<Kundenwahl> Kunden { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtName))]
    public partial Kundenwahl? Kunde { get; set; }

    /// <summary>So heisst der neue Kunde.</summary>
    [ObservableProperty]
    public partial string KundenName { get; set; }

    public bool ZeigtName => Gewaehlt && Kunde is not { Id: not null };

    partial void OnGewaehltChanged(bool value) => _geaendert();
}
