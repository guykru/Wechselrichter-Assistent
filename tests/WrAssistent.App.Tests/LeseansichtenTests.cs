using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Attrappe;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

// «Gerät auslesen» und «Live» mit echtem Fenster gegen ein nachgebautes Gerät.
public sealed class LeseansichtenTests
{
    private static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    private static async Task Bis(Func<bool> erreicht)
    {
        for (var i = 0; i < 400 && !erreicht(); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Testumgebung.Ruhe();
        Assert.True(erreicht());
    }

    private static void Halte(Window fenster, string name)
    {
        var hoehe = fenster.Height;
        var rolle = fenster.Finde<ScrollViewer>("Rolle");
        fenster.Height = Math.Max(hoehe, hoehe + rolle.Extent.Height - rolle.Viewport.Height);
        Testumgebung.Ruhe();
        using var bild = fenster.CaptureRenderedFrame();
        Assert.NotNull(bild);
        if (Environment.GetEnvironmentVariable("WR_BILDER") is { Length: > 0 } ordner)
        {
            Directory.CreateDirectory(ordner);
            bild.Save(Path.Combine(ordner, $"{name}-{(int)fenster.Width}.png"), PngBitmapEncoderOptions.Default);
        }

        fenster.Height = hoehe;
        Testumgebung.Ruhe();
    }

    [AvaloniaTheory]
    [InlineData(1360, 900)]
    [InlineData(1024, 640)]
    public async Task Auslesen_vom_Suchen_bis_zum_Uebernehmen(int breite, int hoehe)
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.Lv15());
        geraet.Register[142] = 0;
        geraet.Register[167] = 20;
        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang(modbus: geraet));
        var anlage = t.Lege(Fuenfzehn);
        t.Oeffne(anlage);
        t.Haupt.OeffneReiter(ReiterId.Auslesen);
        var fenster = t.Zeige(breite, hoehe);
        Halte(fenster, "auslesen-anfang");

        fenster.Finde<Button>("Suchen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Sucht Wechselrichter im Netz", fenster.Texte());
        Halte(fenster, "auslesen-laeuft");
        var modell = (AuslesenModell)t.Haupt.Inhalt!;
        await Bis(() => modell.HatZeilen && !modell.Laeuft);

        Assert.Contains("2 Werte weichen ab, 3 Werte ohne Vergleich", fenster.Texte());
        Assert.Contains("ungleich", fenster.Texte());
        Assert.Contains("Selling First", fenster.Texte());
        Assert.False(fenster.Finde<Button>("Uebernehmen").IsEffectivelyEnabled);
        Halte(fenster, "auslesen-werte");

        fenster.Finde<CheckBox>("Verglichen").IsChecked = true;
        Testumgebung.Ruhe();
        fenster.Finde<Button>("Uebernehmen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("14 Werte übernommen.", fenster.Texte());
        Assert.Equal(14, t.Speicher.Istwerte(anlage.Id).Count);
    }

    [AvaloniaTheory]
    [InlineData(1360, 900)]
    [InlineData(1024, 640)]
    public async Task Fehler_fuehrt_zum_passenden_Feld(int breite, int hoehe)
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang(solarman: logger));
        t.Oeffne(t.Lege(Fuenfzehn));
        t.Haupt.OeffneReiter(ReiterId.Auslesen);
        var fenster = t.Zeige(breite, hoehe);
        var modell = (AuslesenModell)t.Haupt.Inhalt!;
        fenster.Finde<Button>("Suchen").Command!.Execute(null);
        await Bis(() => modell.Hilfe is not null && !modell.Laeuft);
        Halte(fenster, "auslesen-hilfe");

        fenster.Sichtbar<Button>().First(b => b.Content as string == "Eingeben").Command!.Execute(null);
        Testumgebung.Ruhe();

        Assert.True(fenster.Finde<TextBox>("LoggerSeriennummer").IsFocused);
    }

    [AvaloniaFact]
    public async Task Modellkonflikt_laesst_sich_mit_einem_Klick_loesen()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.Lv15());
        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang(modbus: geraet));
        t.Oeffne(t.Lege());
        t.Haupt.OeffneReiter(ReiterId.Auslesen);
        var fenster = t.Zeige();
        var modell = (AuslesenModell)t.Haupt.Inhalt!;
        fenster.Finde<Button>("Suchen").Command!.Execute(null);
        await Bis(() => modell.HatGeraet && !modell.Laeuft);

        Assert.Contains("Deye 15 kW Niedervolt in die Eckdaten übernehmen", fenster.Texte());
        Halte(fenster, "auslesen-konflikt");
    }

    [AvaloniaTheory]
    [InlineData(1360, 900)]
    [InlineData(1024, 640)]
    public async Task Live_zeigt_Werte(int breite, int hoehe)
    {
        await using var geraet = new DeyeAttrappe(false, LiveModellTests.Mittag());
        var zugang = AuslesenModellTests.Zugang(modbus: geraet);
        using var t = new Testumgebung(zugang: zugang);
        var anlage = t.Lege(Fuenfzehn);
        t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        t.Oeffne(anlage);
        t.Haupt.OeffneReiter(ReiterId.Live);
        var fenster = t.Zeige(breite, hoehe);
        var modell = (LiveModell)t.Haupt.Inhalt!;
        await Bis(() => modell.HatWerte);

        Assert.Contains("6.2 kW", fenster.Texte());
        Assert.Contains("Einspeisung", fenster.Texte());
        Halte(fenster, "live");

        // Beim Wechsel der Seite endet die Verbindung.
        t.Haupt.OeffneReiter(ReiterId.Anlage);
        await modell.Lauf.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [AvaloniaFact]
    public void Live_ohne_Geraet_fuehrt_zum_Auslesen()
    {
        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang());
        t.Oeffne(t.Lege(Fuenfzehn));
        t.Haupt.OeffneReiter(ReiterId.Live);
        var fenster = t.Zeige();
        Halte(fenster, "live-ohne");

        fenster.Knopf("Gerät suchen").Command!.Execute(null);
        Testumgebung.Ruhe();

        Assert.IsType<AuslesenModell>(t.Haupt.Inhalt);
    }
}
