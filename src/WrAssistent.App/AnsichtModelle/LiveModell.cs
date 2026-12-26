using System.Globalization;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.DeyeLesen;
using WrAssistent.Verbindung;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Zeigt, was das Gerät gerade leistet, solange die Seite offen ist. Beim Verlassen trennt sie die
/// Verbindung. Gespeichert wird nichts.
/// </summary>
public sealed partial class LiveModell : ObservableObject, IDisposable
{
    private const int Zellenzahl = 20;

    private readonly HauptModell _haupt;
    private readonly AnlageModell _anlage;
    private readonly Geraetezugang _zugang;
    private readonly TimeSpan _takt;
    private readonly CancellationTokenSource _ende = new();

    public LiveModell(HauptModell haupt, AnlageModell anlage, Geraetezugang zugang, TimeSpan? takt = null)
    {
        _haupt = haupt;
        _anlage = anlage;
        _zugang = zugang;
        _takt = takt ?? TimeSpan.FromSeconds(5);
        var angaben = haupt.Dienste.Anlagen.Verbindungsangaben(anlage.Id);
        BrauchtVerbindung = angaben?.Ip is null;
        Lauf = BrauchtVerbindung ? Task.CompletedTask : Laufe(angaben!);
    }

    /// <summary>Endet nach dem Verlassen der Seite.</summary>
    public Task Lauf { get; }

    /// <summary>Für diese Anlage ist noch kein Gerät bekannt.</summary>
    public bool BrauchtVerbindung { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Verbindet))]
    public partial bool HatWerte { get; private set; }

    public bool Verbindet => !HatWerte && Hilfe is null && !BrauchtVerbindung;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Verbindet))]
    public partial Hilfe? Hilfe { get; private set; }

    /// <summary>Gesetzt, wenn die gezeigten Werte nicht mehr aktuell sind.</summary>
    [ObservableProperty]
    public partial string? Unterbruch { get; private set; }

    [ObservableProperty]
    public partial string Stand { get; private set; } = "";

    [ObservableProperty]
    public partial string Geraet { get; private set; } = "";

    /// <summary>Leer, wenn das Gerät keine nennt.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatSeriennummer))]
    public partial string Seriennummer { get; private set; } = "";

    public bool HatSeriennummer => Seriennummer.Length > 0;

    /// <summary>Gesetzt, wenn die Werte vielleicht von einer anderen Anlage stammen.</summary>
    [ObservableProperty]
    public partial string? Seriennummerwarnung { get; private set; }

    [ObservableProperty]
    public partial string Zustand { get; private set; } = "";

    [ObservableProperty]
    public partial string Solar { get; private set; } = "";

    [ObservableProperty]
    public partial string Batterie { get; private set; } = "";

    [ObservableProperty]
    public partial string Batteriestand { get; private set; } = "";

    /// <summary>Breite der Füllung im Schema, 0 bis 141.</summary>
    [ObservableProperty]
    public partial double Batteriefuellung { get; private set; }

    [ObservableProperty]
    public partial string Batterierichtung { get; private set; } = "";

    [ObservableProperty]
    public partial string Netz { get; private set; } = "";

    [ObservableProperty]
    public partial string Netzrichtung { get; private set; } = "";

    [ObservableProperty]
    public partial string Haus { get; private set; } = "";

    [ObservableProperty]
    public partial string Abgabe { get; private set; } = "";

    [ObservableProperty]
    public partial string Auslastung { get; private set; } = "";

    /// <summary>Die Auslastung als Reihe von Zellen, true heisst gefüllt.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<bool> Zellen { get; private set; } = [];

    [ObservableProperty]
    public partial bool SolarFliesst { get; private set; }

    [ObservableProperty]
    public partial bool BatterieLaedt { get; private set; }

    [ObservableProperty]
    public partial bool BatterieEntlaedt { get; private set; }

    [ObservableProperty]
    public partial bool NetzBezug { get; private set; }

    [ObservableProperty]
    public partial bool NetzEinspeisung { get; private set; }

    [ObservableProperty]
    public partial bool HausFliesst { get; private set; }

    public void Dispose() => _ende.Cancel();

    [RelayCommand]
    private void ZumAuslesen() => _haupt.OeffneReiter(ReiterId.Auslesen);

    private async Task Laufe(Verbindungsangaben angaben)
    {
        var ct = _ende.Token;
        try
        {
            while (true)
            {
                try
                {
                    await LiesFortlaufend(angaben, ct);
                }
                catch (Exception e) when (e is VerbindungsFehler or SocketException)
                {
                    if (HatWerte)
                    {
                        Unterbruch = $"Verbindung unterbrochen. Die Werte sind von {Stand}.";
                    }
                    else
                    {
                        Hilfe = new Hilfe(e is VerbindungsFehler
                            ? "Das Gerät meldet sich, liefert aber keine Live-Werte."
                            : "Windows erlaubt gerade keinen Zugriff auf das Netz.", []);
                    }
                }

                // Danach neu verbinden, solange die Seite offen ist.
                await Task.Delay(_takt, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Seite verlassen.
        }
    }

    private async Task LiesFortlaufend(Verbindungsangaben angaben, CancellationToken ct)
    {
        var versuch = await _zugang.VerbindeAsync(null, angaben, ct);
        await using var sitzung = versuch.Sitzung;
        ct.ThrowIfCancellationRequested();
        if (sitzung?.Geraet.ModellId is null)
        {
            if (HatWerte)
            {
                Unterbruch = $"Verbindung unterbrochen. Die Werte sind von {Stand}.";
            }
            else
            {
                Hilfe = versuch.Hilfe;
            }

            return;
        }

        while (true)
        {
            var werte = await sitzung.LiveAsync(ct);
            ct.ThrowIfCancellationRequested();
            Zeige(sitzung.Geraet, werte);
            await Task.Delay(_takt, ct);
        }
    }

    private void Zeige(Geraet geraet, Livewerte w)
    {
        Hilfe = null;
        Unterbruch = null;
        Stand = _haupt.Dienste.Jetzt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        Geraet = $"{geraet.LeistungKw?.ToString("0.#", CultureInfo.InvariantCulture)}\u00a0kW";
        Seriennummer = geraet.Seriennummer;
        Seriennummerwarnung = Seriennummern.Warnung(_anlage.Seriennummer, geraet.Seriennummer);
        Zustand = Zustandstext(w.Zustand);

        Solar = Watt(w.SolarW);
        Batterie = Watt(w.BatterieW);
        Batteriestand = w.BatterieProzent is { } p ? $"{p}\u00a0%" : "–";
        Batteriefuellung = 1.41 * (w.BatterieProzent ?? 0);
        Batterierichtung = Richtung(w.BatterieW, "entlädt", "lädt");
        Netz = Watt(w.NetzW);
        Netzrichtung = Richtung(w.NetzW, "Bezug", "Einspeisung");
        Haus = Watt(w.HausW);
        Abgabe = Watt(w.AbgabeW);
        Auslastung = w.AuslastungProzent is { } a ? $"{a}\u00a0% von {Geraet}" : "nicht gelesen";
        var gefuellt = (int)Math.Ceiling((w.AuslastungProzent ?? 0) / (100.0 / Zellenzahl));
        Zellen = [.. Enumerable.Range(0, Zellenzahl).Select(i => i < gefuellt)];

        SolarFliesst = w.SolarW > 0;
        BatterieEntlaedt = w.BatterieW > 0;
        BatterieLaedt = w.BatterieW < 0;
        NetzBezug = w.NetzW > 0;
        NetzEinspeisung = w.NetzW < 0;
        HausFliesst = w.HausW > 0;
        HatWerte = true;
    }

    internal static string Zustandstext(Betriebszustand zustand) => zustand switch
    {
        Betriebszustand.Normal => "In Betrieb",
        Betriebszustand.Bereitschaft => "Bereitschaft",
        Betriebszustand.Selbsttest => "Selbsttest",
        Betriebszustand.Alarm => "Alarm",
        Betriebszustand.Fehler => "Fehler",
        _ => "Zustand unbekannt",
    };

    private static string Richtung(int? watt, string positiv, string negativ) =>
        watt switch { > 0 => positiv, < 0 => negativ, _ => "" };

    // Die Richtung steht daneben, darum ohne Vorzeichen.
    private static string Watt(int? watt) => watt is not { } w ? "–"
        : Math.Abs(w) < 1000 ? $"{Math.Abs(w)}\u00a0W"
        : (Math.Abs(w) / 1000m).ToString("0.0", CultureInfo.InvariantCulture) + "\u00a0kW";
}
