using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein kleines Bild mit Knopf zum Löschen.</summary>
public sealed partial class Fotokachel(Foto foto, Action<Fotokachel> loesche) : ObservableObject
{
    public Foto Foto { get; } = foto;

    /// <summary>Null, solange es lädt oder wenn die Datei fehlt.</summary>
    [ObservableProperty]
    public partial Bitmap? Bild { get; set; }

    /// <summary>Steht statt des Bildes da, wenn es keines gibt.</summary>
    [ObservableProperty]
    public partial string? Mangel { get; set; }

    public IRelayCommand Loesche => field ??= new RelayCommand(() => loesche(this));

    /// <summary>Gibt das Bild frei. Es darf nirgends mehr angezeigt sein, darum zuerst die Bindung lösen.</summary>
    public void Raeume()
    {
        var bild = Bild;
        Bild = null;
        bild?.Dispose();
    }
}

/// <summary>Die Fotos eines Schritts oder eines Typenschilds. Lesen und Kopieren laufen neben der Oberfläche.</summary>
public sealed partial class Fotoliste : ObservableObject, IDisposable
{
    private const int Bildbreite = 224;

    private readonly HauptModell _haupt;
    private readonly Guid _anlageId;
    private readonly string _schrittId;
    private readonly Action<string> _nachFehler;
    private bool _geschlossen;

    /// <param name="nachFehler">Läuft, wenn Dateien nicht übernommen sind, auch lange nach dem Auswählen.</param>
    public Fotoliste(HauptModell haupt, Guid anlageId, string schrittId, Action<string> nachFehler,
        string knopfName = "Foto hinzufügen")
    {
        _nachFehler = nachFehler;
        KnopfName = knopfName;
        _haupt = haupt;
        _anlageId = anlageId;
        _schrittId = schrittId;
        foreach (var foto in Speicher.Fotos(anlageId).Where(f => f.SchrittId == schrittId))
        {
            Zeige(foto);
        }
    }

    /// <summary>Für die Sprachausgabe, wo mehrere solche Knöpfe auf einer Seite stehen.</summary>
    public string KnopfName { get; }

    public ObservableCollection<Fotokachel> Kacheln { get; } = [];

    public bool HatFotos => Kacheln.Count > 0;

    /// <summary>Wie viele Dateien noch kopiert werden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial int Laufend { get; private set; }

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    public string Text => Laufend > 0 ? "Wird übernommen …"
        : Kacheln.Count == 0 ? "Noch kein Foto"
        : Kacheln.Count == 1 ? "1 Foto"
        : $"{Kacheln.Count} Fotos";

    private FotoSpeicher Speicher => _haupt.Dienste.Fotos;

    [RelayCommand]
    private async Task Waehle()
    {
        IReadOnlyList<string> pfade = [];
        try
        {
            pfade = _haupt.Dialoge is { } dialoge ? await dialoge.WaehleFotos() : [];
        }
        // Ein Dateifenster, das nicht aufgeht, soll die App nicht beenden.
        catch (Exception e)
        {
            MeldeFehler($"Die Fotos lassen sich nicht auswählen: {e.Message}");
        }

        if (pfade.Count > 0)
        {
            await Uebernimm(pfade);
        }
    }

    /// <summary>Kopiert die Dateien zum Schritt. Eine unbrauchbare hält die anderen nicht auf.</summary>
    public async Task Uebernimm(IReadOnlyList<string> pfade)
    {
        var fehler = new List<string>();
        // Läuft noch eine andere Übernahme, bleibt ihr Fehler stehen.
        if (Laufend == 0)
        {
            Fehler = null;
        }

        Laufend += pfade.Count;
        foreach (var pfad in pfade)
        {
            try
            {
                var foto = await Task.Run(() => Speicher.Importiere(_anlageId, _schrittId, pfad));
                if (!_geschlossen)
                {
                    Zeige(foto);
                }
            }
            catch (Exception e) when (e is FotoFehler or ObjectDisposedException || HauptModell.IstSpeicherfehler(e))
            {
                fehler.Add($"{Path.GetFileName(pfad)}: {e.Message}");
            }

            Laufend--;
        }

        if (fehler.Count > 0)
        {
            var text = string.Join("\n", fehler);
            MeldeFehler(text);
            _nachFehler(text);
        }
    }

    public void MeldeFehler(string text) => Fehler = Fehler is null ? text : $"{Fehler}\n{text}";

    public void Dispose()
    {
        _geschlossen = true;
        foreach (var kachel in Kacheln)
        {
            kachel.Raeume();
        }
    }

    private void Zeige(Foto foto)
    {
        var kachel = new Fotokachel(foto, FrageLoeschen);
        Kacheln.Add(kachel);
        MeldeAnzahl();
        LadeBild(kachel);
    }

    private void LadeBild(Fotokachel kachel) =>
        _ = LadeBild(Speicher, kachel, () => !_geschlossen && Kacheln.Contains(kachel));

    /// <param name="nochNoetig">Falsch, wenn die Kachel inzwischen weg ist. Dann wird das Bild gleich freigegeben.</param>
    internal static async Task LadeBild(FotoSpeicher speicher, Fotokachel kachel, Func<bool> nochNoetig)
    {
        try
        {
            var pfad = speicher.Pfad(kachel.Foto);
            var bild = await Task.Run(() =>
            {
                using var strom = FotoSpeicher.Oeffne(pfad);
                return Bitmap.DecodeToWidth(strom, Bildbreite);
            });
            if (!nochNoetig())
            {
                bild.Dispose();
            }
            else
            {
                kachel.Bild = bild;
            }
        }
        // Eine beschädigte Datei meldet sich je nach Schaden anders. Die Kachel bleibt, damit man sie löschen kann.
        catch (Exception e)
        {
            kachel.Mangel = e is FileNotFoundException or DirectoryNotFoundException ? "Foto fehlt" : "nicht lesbar";
        }
    }

    private void FrageLoeschen(Fotokachel kachel) => _haupt.Frage("Foto löschen?",
        "Gelöscht wird die Kopie in dieser App. Das lässt sich nicht rückgängig machen.", "Foto löschen",
        () => Loesche(kachel));

    private void Loesche(Fotokachel kachel)
    {
        // Zuerst freigeben: Windows löscht keine Datei, die noch offen ist.
        kachel.Raeume();
        Fehler = null;
        try
        {
            Speicher.Loesche(kachel.Foto.Id);
        }
        catch (FotoFehler e)
        {
            // Der Eintrag ist weg, nur die Datei blieb liegen. Der Text nennt sie.
            Fehler = e.Message;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Nicht gelöscht: {e.Message}";
            LadeBild(kachel);
            return;
        }

        Kacheln.Remove(kachel);
        MeldeAnzahl();
    }

    private void MeldeAnzahl()
    {
        OnPropertyChanged(nameof(HatFotos));
        OnPropertyChanged(nameof(Text));
    }
}
