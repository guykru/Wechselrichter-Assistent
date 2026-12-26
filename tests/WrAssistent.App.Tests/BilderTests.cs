using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

// Zeichnet die wichtigsten Zustände. Mit der Umgebungsvariable WR_BILDER=<Ordner> landen sie dort als PNG.
public sealed class BilderTests
{
    public static TheoryData<string, int, int> Faelle()
    {
        var faelle = new TheoryData<string, int, int>();
        foreach (var name in new[]
                 {
                     "start", "leer", "anlage", "anlage-offen", "anlage-warnung", "neu", "hochvolt", "unbekannt",
                     "loeschen", "startfehler", "fokus-knopf", "fokus-feld",
                     "pruefung", "pruefung-leer", "pruefung-ordnung",
                     "backup-leer", "backup-gesichert", "backup-fehler", "backup-passwort", "backup-rueckfrage",
                 })
        {
            faelle.Add(name, 1360, 900);
            faelle.Add(name, 1024, 640);
        }

        return faelle;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Faelle))]
    public async Task Zustand_laesst_sich_zeichnen(string name, int breite, int hoehe)
    {
        using var t = new Testumgebung(mitEinrichtung: true, uhr: new Testuhr());
        await SicherungAnsichtTests.Bereite(t, name);
        var fenster = Bereite(t, name, breite, hoehe);
        Halte(fenster, $"{name}-{breite}x{hoehe}");

        if (fenster.Sichtbar<ScrollViewer>().FirstOrDefault(s => s.Name == "Rolle") is { } rolle
            && rolle.Extent.Height > rolle.Viewport.Height + 1)
        {
            // Dieselbe Seite noch einmal ganz, damit nichts ungesehen bleibt.
            fenster.Height = hoehe + rolle.Extent.Height - rolle.Viewport.Height;
            Halte(fenster, $"{name}-{breite}x{hoehe}-ganz");
        }

        if (fenster != t.Fenster)
        {
            fenster.Close();
        }
    }

    private static Window Bereite(Testumgebung t, string name, int breite, int hoehe)
    {
        switch (name)
        {
            case "start":
                t.Lege(erledigt: 5);
                t.Lege(new("hv-30", "hv-5", 8, 28000, 0.92m, false, false), "Werkstatt Muster", ort: "Uster",
                    erledigt: 11);
                t.Lege(Testumgebung.Zwoelf with { Module = 2, Wp = 7200, CosPhi = 0.9m }, "Hof Vorlage",
                    ort: "Hinwil", erledigt: 11);
                t.Lege(name: "Haus Bestand", art: Anlagenart.Bestand, ort: "Stäfa");
                t.StarteNeu();
                t.Haupt.Sicherung = new Sicherungsstand("Backup heute, 07:42", true);
                break;
            case "leer":
                break;
            case "anlage":
                t.Oeffne(t.Lege(erledigt: 5));
                break;
            case "anlage-offen":
                var m = t.Oeffne(t.Lege(new("lv-15", "lv-16", 3, 15000, 0.9m, true, true)));
                m.Sollwerte.First(z => z.Feld == "Max A Charge").Eingabe = "180";
                m.Sollwerte.First(z => z.Feld == "Max A Discharge").Eingabe = "400";
                break;
            case "anlage-warnung":
                var w = t.Oeffne(t.Lege(erledigt: 5));
                w.WenigerModuleCommand.Execute(null);
                w.WenigerModuleCommand.Execute(null);
                w.WpText = "9.6";
                break;
            case "neu":
                t.Haupt.NeueAnlage();
                break;
            case "hochvolt":
                t.Oeffne(t.Lege(new("hv-30", "hv-5", 8, 28000, 0.95m, false, false), "Werkstatt Muster"));
                break;
            case "unbekannt":
                t.Oeffne(t.Lege(Testumgebung.Zwoelf with { ModellId = AnlageModell.AnderesModell }, "Neue Anlage", ort: ""));
                break;
            case "loeschen":
                t.Haupt.FrageLoeschen(t.Oeffne(t.Lege()));
                t.Haupt.Rueckfrage!.Nein.Execute(null);
                var fenster = t.Zeige(breite, hoehe);
                t.Haupt.FrageLoeschen(t.Haupt.Gewaehlt!);
                Testumgebung.Ruhe();
                return fenster;
            case "fokus-knopf" or "fokus-feld":
                t.Oeffne(t.Lege(erledigt: 5));
                var mitFokus = t.Zeige(breite, hoehe);
                if (name == "fokus-knopf")
                {
                    mitFokus.Finde<TextBox>("Ort").Focus();
                    mitFokus.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                }
                else
                {
                    mitFokus.Finde<ComboBox>("CosPhi").Focus(NavigationMethod.Tab);
                }

                return mitFokus;
            case "pruefung" or "pruefung-leer" or "pruefung-ordnung":
                PruefungTests.Bereite(t, name);
                break;
            case "startfehler":
                var fehler = new Hauptfenster(() => StartfehlerModell.Aus(
                    new DatenbankUnlesbar("Die Datei «daten.db» ist keine lesbare Datenbank."), @"C:\Daten\daten.db"))
                    { Width = breite, Height = hoehe };
                fehler.Show();
                return fehler;
        }

        return t.Zeige(breite, hoehe);
    }

    private static void Halte(Window fenster, string name)
    {
        Testumgebung.Ruhe();
        using var bild = fenster.CaptureRenderedFrame();
        Assert.NotNull(bild);
        Assert.Equal(new PixelSize((int)fenster.Width, (int)fenster.Height), bild.PixelSize);
        if (Environment.GetEnvironmentVariable("WR_BILDER") is { Length: > 0 } ordner)
        {
            Directory.CreateDirectory(ordner);
            bild.Save(Path.Combine(ordner, name + ".png"), PngBitmapEncoderOptions.Default);
        }
    }
}
