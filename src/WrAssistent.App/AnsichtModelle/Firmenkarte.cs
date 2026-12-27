using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Name, Adresse, Telefon und Logo für den Kopf der PDF.</summary>
public sealed partial class Firmenkarte : ObservableObject, IDisposable
{
    private readonly HauptModell _haupt;
    private Firma _gespeichert;
    private bool _geschlossen;

    public Firmenkarte(HauptModell haupt)
    {
        _haupt = haupt;
        _gespeichert = haupt.Dienste.Firma.Lies();
        Name = _gespeichert.Name;
        Adresse = _gespeichert.Adresse;
        Telefon = _gespeichert.Telefon;
        ZeigeLogo();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstLeer))]
    public partial string Name { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstLeer))]
    public partial string Adresse { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstLeer))]
    public partial string Telefon { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatLogo), nameof(LogoKnopf), nameof(IstLeer))]
    public partial Bitmap? Logobild { get; private set; }

    public bool HatLogo => _gespeichert.Logo is not null;

    public string LogoKnopf => HatLogo ? "Anderes Logo wählen" : "Logo wählen";

    public bool IstLeer => !HatLogo && string.IsNullOrWhiteSpace(Name + Adresse + Telefon);

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    private Firma Eingegeben => _gespeichert with { Name = Name, Adresse = Adresse, Telefon = Telefon };

    public string? Ungespeichert => Eingegeben == _gespeichert ? null : "Die Firmendaten sind noch nicht gespeichert.";

    public void Uebernimm()
    {
        if (Eingegeben != _gespeichert)
        {
            Speichere(Eingegeben);
        }
    }

    public void Dispose()
    {
        _geschlossen = true;
        Tausche(null);
    }

    [RelayCommand]
    private async Task LogoWaehlen()
    {
        try
        {
            if (_haupt.Dialoge is not { } dialoge || await dialoge.WaehleLogo() is not { } pfad)
            {
                return;
            }

            var logo = await Task.Run(() => Firmenlogo.Lies(pfad));
            // Wer inzwischen weitergegangen ist, hat vielleicht schon andere Daten offen.
            if (!_geschlossen && Speichere(Eingegeben with { Logo = logo }))
            {
                ZeigeLogo();
            }
        }
        // Ein Dateifenster, das nicht aufgeht, soll die App nicht beenden.
        catch (Exception e)
        {
            Fehler = $"Das Logo ist nicht übernommen. {e.Message}";
        }
    }

    [RelayCommand]
    private void LogoEntfernen()
    {
        if (Speichere(Eingegeben with { Logo = null }))
        {
            ZeigeLogo();
        }
    }

    private bool Speichere(Firma firma)
    {
        try
        {
            _haupt.Dienste.Firma.Speichere(firma);
            _gespeichert = firma;
            Fehler = null;
            return true;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Nicht gespeichert: {e.Message}";
            return false;
        }
    }

    private void ZeigeLogo()
    {
        Bitmap? bild = null;
        if (_gespeichert.Logo is { } logo)
        {
            try
            {
                using var strom = new MemoryStream(logo);
                bild = new Bitmap(strom);
            }
            // Aus einem alten Backup kann etwas Unlesbares kommen. Es lässt sich dann ersetzen oder entfernen.
            catch (Exception)
            {
                Fehler = "Das gespeicherte Logo lässt sich nicht lesen. Wähle es neu.";
            }
        }

        Tausche(bild);
        OnPropertyChanged(nameof(HatLogo));
        OnPropertyChanged(nameof(LogoKnopf));
        OnPropertyChanged(nameof(IstLeer));
    }

    // Erst die Anzeige lösen, dann freigeben.
    private void Tausche(Bitmap? neu)
    {
        var alt = Logobild;
        Logobild = neu;
        alt?.Dispose();
    }
}
