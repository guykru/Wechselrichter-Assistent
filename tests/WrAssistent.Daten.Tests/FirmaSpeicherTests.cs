using SkiaSharp;

namespace WrAssistent.Daten.Tests;

// Alle Angaben sind erfunden.
public sealed class FirmaSpeicherTests : IDisposable
{
    private readonly Testordner _ordner = new();
    private Datenbank _db;

    public FirmaSpeicherTests() => _db = Datenbank.Oeffne(_ordner.Datei());

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private FirmaSpeicher Speicher => new(_db);

    private string Bild(int breite, int hoehe, SKColor farbe, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bild = new SKBitmap(breite, hoehe);
        bild.Erase(farbe);
        using var daten = bild.Encode(format, 90);
        var pfad = _ordner.Datei($"logo-{Guid.NewGuid():N}");
        File.WriteAllBytes(pfad, daten.ToArray());
        return pfad;
    }

    [Fact]
    public void Ohne_Angaben_ist_alles_leer()
    {
        Assert.True(Speicher.Lies().IstLeer);
        Assert.Equal("", Speicher.Lies().Name);
    }

    [Fact]
    public void Angaben_ueberstehen_einen_Neustart()
    {
        Speicher.Speichere(new Firma("Muster Solar AG", "Beispielweg 1\n8000 Zürich", "000 000 00 00", [1, 2, 3]));
        _db.Dispose();
        _db = Datenbank.Oeffne(_ordner.Datei());

        var firma = Speicher.Lies();

        Assert.False(firma.IstLeer);
        Assert.Equal(("Muster Solar AG", "Beispielweg 1\n8000 Zürich", "000 000 00 00"),
            (firma.Name, firma.Adresse, firma.Telefon));
        Assert.Equal([1, 2, 3], firma.Logo!);
    }

    // Firmendaten sind Beiwerk. Ohne sie muss die App trotzdem Protokolle schreiben.
    [Theory]
    [InlineData("kein json")]
    [InlineData("null")]
    [InlineData("{}")]
    public void Unlesbares_gilt_als_leer(string text)
    {
        new Einstellungen(_db).Setze("firma", text);

        Assert.True(Speicher.Lies().IstLeer);
    }

    [Fact]
    public void Leerzeichen_allein_sind_keine_Angabe() => Assert.True(new Firma(" ", "\n", "", null).IstLeer);

    [Theory]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    public void Grosses_Logo_wird_verkleinert(SKEncodedImageFormat format)
    {
        using var logo = SKBitmap.Decode(Firmenlogo.Lies(Bild(2400, 600, SKColors.SteelBlue, format)));

        Assert.Equal((800, 200), (logo.Width, logo.Height));
    }

    [Fact]
    public void Kleines_Logo_bleibt_wie_es_ist()
    {
        using var logo = SKBitmap.Decode(Firmenlogo.Lies(Bild(120, 40, SKColors.SteelBlue)));

        Assert.Equal((120, 40), (logo.Width, logo.Height));
    }

    // Auf dem Papier ist der Grund weiss.
    [Fact]
    public void Durchsichtiges_wird_weiss()
    {
        using var logo = SKBitmap.Decode(Firmenlogo.Lies(Bild(50, 50, SKColors.Transparent)));

        Assert.Equal(SKColors.White, logo.GetPixel(25, 25));
    }

    [Fact]
    public void Was_kein_Bild_ist_wird_abgelehnt()
    {
        var pfad = _ordner.Datei("logo.png");
        File.WriteAllText(pfad, "kein Bild");

        Assert.Throws<FotoFehler>(() => Firmenlogo.Lies(pfad));
        Assert.Throws<FotoFehler>(() => Firmenlogo.Lies(_ordner.Datei("fehlt.png")));
    }
}
