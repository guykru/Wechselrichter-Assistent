using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App;

/// <summary>
/// Prüft ohne Fenster, ob die installierte App vollständig ist: Regeln, Schriften, Bilder, Datenbank, PDF und
/// Sicherung. Er arbeitet nur in einem eigenen Ordner unter «Temp», nie mit den Daten des Benutzers, und
/// greift nie auf das Netzwerk zu.
/// </summary>
internal sealed class Selbsttest : IDisposable
{
    public const string Schalter = "--selbsttest";

    private readonly string _ordner = Directory.CreateTempSubdirectory("wra-selbsttest-").FullName;
    private readonly string _passwort = Guid.NewGuid().ToString("N");
    private readonly TextWriter _protokoll;
    private Dienste? _dienste;
    private Anlage? _anlage;
    private Kunde? _kunde;

    private Selbsttest(TextWriter protokoll) => _protokoll = protokoll;

    private string Datenbankpfad => Path.Combine(_ordner, "daten", "daten.db");

    private string Fotopfad => Path.Combine(_ordner, "bild.jpg");

    /// <summary>Liefert den Exit-Code: 0 bestanden, 1 nicht bestanden.</summary>
    /// <param name="logpfad">Hier steht danach, was geprüft wurde. Ohne Pfad zählt nur der Exit-Code.</param>
    /// <param name="starteOberflaeche">Richtet Avalonia ein, ohne ein Fenster zu öffnen.</param>
    public static int Laufe(string? logpfad, Action starteOberflaeche)
    {
        try
        {
            // Jede Zeile geht gleich auf den Datenträger: Stürzt ein Teil ab, steht der vorige noch da.
            using var protokoll = logpfad is null
                ? TextWriter.Null
                : new StreamWriter(logpfad, append: false, new UTF8Encoding(false)) { AutoFlush = true };
            bool bestanden;
            using (var test = new Selbsttest(protokoll))
            {
                bestanden = test.PruefeAlles(starteOberflaeche);
            }

            protokoll.WriteLine(bestanden ? "Selbsttest bestanden" : "Selbsttest nicht bestanden");
            return bestanden ? 0 : 1;
        }
        // Ohne Protokoll oder Arbeitsordner gibt es keine Aussage, also nicht bestanden.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    private bool PruefeAlles(Action starteOberflaeche)
    {
        _protokoll.WriteLine($"Wechselrichter-Assistent {typeof(Selbsttest).Assembly.GetName().Version?.ToString(3)}");
        _protokoll.WriteLine($"Ordner: {_ordner}");

        // Die Teile bauen aufeinander auf, nach dem ersten Fehler ist Schluss.
        return Pruefe("Regeln", PruefeRegeln)
            && Pruefe("Bilder", PruefeBilder)
            && Pruefe("Oberfläche und Schriften", () =>
            {
                starteOberflaeche();
                PruefeSchrift("Red Hat Text");
                PruefeSchrift("Red Hat Display");
            })
            && Pruefe("Datenbank anlegen", LegeDatenbankAn)
            && Pruefe("Datenbank wieder öffnen", OeffneNochmals)
            && Pruefe("PDF", SchreibePdf)
            && Pruefe("Sicherung und Wiederherstellung", SichereUndStelleWiederHer);
    }

    private bool Pruefe(string teil, Action arbeit)
    {
        try
        {
            arbeit();
            _protokoll.WriteLine($"OK {teil}");
            return true;
        }
        // Jede Ausnahme ist ein Ergebnis. Fehlt eine Bibliothek, steht der Grund nur in der ganzen Meldung.
        catch (Exception e)
        {
            _protokoll.WriteLine($"FEHLER {teil}");
            _protokoll.WriteLine(e);
            return false;
        }
    }

    private static void PruefeRegeln()
    {
        var modul = new DeyeModul();
        Verlange(modul.Modelle.Count > 0 && modul.Batterien.Count > 0, "Die Regeln enthalten keine Geräte.");
        Verlange(modul.Berechne(Beispiel(modul)).Werte.Any(w => w.Wert is not null), "Es gibt keinen Sollwert.");
    }

    private void PruefeBilder()
    {
        using var bild = new SKBitmap(320, 200);
        bild.Erase(SKColors.Orange);
        using (var daten = bild.Encode(SKEncodedImageFormat.Jpeg, 90))
        {
            File.WriteAllBytes(Fotopfad, daten.ToArray());
        }

        using var gelesen = SKBitmap.Decode(Fotopfad);
        Verlange(gelesen is { Width: 320, Height: 200 }, "Das Bild kam nicht gleich zurück.");
        var farbe = gelesen!.GetPixel(160, 100);
        Verlange(farbe is { Red: > 240, Green: > 150 and < 180, Blue: < 15 }, $"Die Farbe stimmt nicht: {farbe}");
    }

    private static void PruefeSchrift(string name)
    {
        var schrift = new Typeface(new FontFamily($"avares://WrAssistent.App/Schriften#{name}"));
        Verlange(FontManager.Current.TryGetGlyphTypeface(schrift, out var glyphen) && glyphen.FamilyName == name,
            $"Die Schrift {name} fehlt.");

        // Einmal zeichnen: Das braucht auch HarfBuzz und die Verbindung von Avalonia zu Skia.
        using var flaeche = new RenderTargetBitmap(new PixelSize(200, 40));
        using (var zeichnung = flaeche.CreateDrawingContext())
        {
            zeichnung.DrawText(new FormattedText("Grüezi", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, schrift, 24, Brushes.Black), new Point(4, 4));
        }

        using var strom = new MemoryStream();
        flaeche.Save(strom, PngBitmapEncoderOptions.Default);
        using var bild = SKBitmap.Decode(strom.ToArray());
        Verlange(bild.Pixels.Any(p => p.Alpha > 200), $"Die Schrift {name} zeichnet nichts.");
    }

    private void LegeDatenbankAn()
    {
        var modul = new DeyeModul();
        _dienste = new Dienste(Datenbank.Oeffne(Datenbankpfad), modul);
        _anlage = new Anlage(Guid.NewGuid(), "Selbsttest", "Beispielort", Anlagenart.Neu, Beispiel(modul), "", "", "",
            _dienste.Jetzt);
        _dienste.Anlagen.Speichere(_anlage);
        _kunde = new Kunde(Guid.NewGuid(), "Familie Beispiel", "", "", "", "");
        _dienste.Kunden.Speichere(_kunde);
        _dienste.Kunden.OrdneZu(_anlage.Id, _kunde.Id);
        _dienste.Verlauf.NotiereBesuch(_kunde.Id, _anlage.Id, _dienste.Jetzt, "Beispielbesuch");
        _dienste.Fotos.Importiere(_anlage.Id, modul.Schritte(_anlage.Eckdaten)[0].Id, Fotopfad);
    }

    private void OeffneNochmals()
    {
        _dienste!.Dispose();
        _dienste = new Dienste(Datenbank.Oeffne(Datenbankpfad), new DeyeModul());
        PruefeInhalt(_dienste);
    }

    private void SchreibePdf()
    {
        var pfad = Path.Combine(_ordner, "protokoll.pdf");
        Protokollablage.Schreibe(Protokollablage.Einrichtung(_dienste!, _anlage!.Id), pfad);
        var daten = File.ReadAllBytes(pfad);
        Verlange(daten.Length > 10_000 && daten.AsSpan().StartsWith("%PDF-"u8), "Das PDF ist unvollständig.");
    }

    private void SichereUndStelleWiederHer()
    {
        var ziel = Directory.CreateDirectory(Path.Combine(_ordner, "sicherungen")).FullName;
        var ergebnis = _dienste!.Sicherung.Erstelle(ziel, _passwort);
        Verlange(ergebnis is { Erfolg: true, Anlagen: 1, Warnungen: null },
            ergebnis.Fehler ?? string.Join(' ', ergebnis.Warnungen ?? ["Die Sicherung ist unvollständig."]));

        var zweiter = Directory.CreateDirectory(Path.Combine(_ordner, "zweiter-rechner")).FullName;
        var wiederherstellung = new Wiederherstellung(TimeProvider.System);
        Verlange(wiederherstellung.Pruefe(ergebnis.Pfad!, _passwort).Anlagen == 1, "In der Sicherung fehlt die Anlage.");
        wiederherstellung.StelleWiederHer(ergebnis.Pfad!, _passwort, zweiter);

        using var dienste = new Dienste(Datenbank.Oeffne(Path.Combine(zweiter, "daten.db")), new DeyeModul());
        PruefeInhalt(dienste);
    }

    private void PruefeInhalt(Dienste dienste)
    {
        Verlange(dienste.Anlagen.Alle().SingleOrDefault() == _anlage, "Die Anlage kam nicht gleich zurück.");
        Verlange(dienste.Kunden.Alle().SingleOrDefault() == _kunde
            && dienste.Kunden.Zuordnung().GetValueOrDefault(_anlage!.Id) == _kunde!.Id, "Der Kunde kam nicht gleich zurück.");
        Verlange(dienste.Verlauf.Kunde(_kunde!.Id).SingleOrDefault() is { Text: "Beispielbesuch" }, "Der Verlauf fehlt.");
        var foto = dienste.Fotos.Fotos(_anlage!.Id).SingleOrDefault();
        Verlange(foto is not null && File.Exists(dienste.Fotos.Pfad(foto)), "Das Foto fehlt.");
    }

    private static Eckdaten Beispiel(IHerstellerModul modul)
    {
        var modell = modul.Modelle[0];
        return new Eckdaten(modell.Id, modul.Batterien.First(b => b.Art == modell.Art).Id, 4, 9600, null, false, false);
    }

    private static void Verlange(bool bedingung, string meldung)
    {
        if (!bedingung)
        {
            throw new InvalidOperationException(meldung);
        }
    }

    public void Dispose()
    {
        _dienste?.Dispose();
        try
        {
            Directory.Delete(_ordner, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Die Prüfung selbst ist davon nicht betroffen.
            _protokoll.WriteLine($"Hinweis: Der Ordner liess sich nicht löschen. {e.Message}");
        }
    }
}
