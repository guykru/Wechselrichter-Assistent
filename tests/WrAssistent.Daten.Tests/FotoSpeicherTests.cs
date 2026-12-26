using System.Security.Cryptography;
using SkiaSharp;
using WrAssistent.Kern;
using static WrAssistent.Daten.Tests.Testbilder;

namespace WrAssistent.Daten.Tests;

public sealed class FotoSpeicherTests : IDisposable
{
    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly FotoSpeicher _fotos;
    private readonly Guid _anlage = Guid.NewGuid();

    public FotoSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _fotos = new FotoSpeicher(_db);
        LegeAnlageAn(_anlage);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    [Fact]
    public void Foto_wird_kopiert()
    {
        var quelle = Quelle("bild.jpg", Jpeg());

        var foto = _fotos.Importiere(_anlage, "typenschild", quelle);

        Assert.Equal(Jpeg(), File.ReadAllBytes(quelle));
        Assert.Equal(Jpeg(), Inhalt(foto));
        Assert.Equal(Pruefsumme(Jpeg()), foto.Sha256);
        Assert.Equal(foto.Id.ToString("N") + ".jpg", foto.Dateiname);
        Assert.Equal(_ordner.Datei(Path.Combine("fotos", foto.Dateiname)), _fotos.Pfad(foto));
        Assert.Equal((_anlage, "typenschild"), (foto.AnlageId, foto.SchrittId));
        Assert.Equal(foto, Assert.Single(_fotos.Fotos(_anlage)));
    }

    [Fact]
    public void Fotos_bleiben_in_der_Reihenfolge_des_Imports_auch_nach_einem_Neustart()
    {
        var andere = Guid.NewGuid();
        LegeAnlageAn(andere);
        var quelle = Quelle("bild.png", Png());
        var erwartet = Enumerable.Range(0, 5).Select(i => _fotos.Importiere(_anlage, $"s{i}", quelle)).ToList();
        _fotos.Importiere(andere, "s", quelle);
        _db.Dispose();

        using var db = Datenbank.Oeffne(_ordner.Datei());

        Assert.Equal(erwartet, new FotoSpeicher(db).Fotos(_anlage));
    }

    [Fact]
    public void Standort_wird_entfernt()
    {
        var mitStandort = MitSegmenten(Jpeg(),
            Exif(1),
            Segment(0xE1, "http://ns.adobe.com/xap/1.0/\0" + Geheim),
            Segment(0xED, "Photoshop 3.0\0" + Geheim),
            Segment(0xE2, "MPF\0" + Geheim),
            Segment(0xEB, Geheim),
            Segment(0xFE, Geheim));

        var foto = Importiere("bild.jpg", mitStandort);

        // Verlustfrei: Übrig bleibt Byte für Byte das Bild ohne die Zusätze.
        Assert.Equal(Jpeg(), Inhalt(foto));
        Assert.Equal(Pruefsumme(Jpeg()), foto.Sha256);
        Assert.False(Enthaelt(Inhalt(foto), Geheim));
    }

    [Fact]
    public void Farbprofil_und_Adobe_Segment_bleiben()
    {
        var behalten = MitSegmenten(Jpeg(),
            Segment(0xE2, "ICC_PROFILE\0\u0001\u0001Profil"),
            Segment(0xEE, "Adobe\0d\0\0\0\0\0"));

        var foto = Importiere("bild.jpg", behalten);

        Assert.Equal(behalten, Inhalt(foto));
    }

    [Fact]
    public void Angehaengtes_zweites_Bild_wird_abgeschnitten()
    {
        // So legen Telefone Tiefen- oder Vorschaubilder ab, samt eigenem Standort.
        var foto = Importiere("bild.jpg", [.. Jpeg(), .. MitSegmenten(Jpeg(), Exif(1))]);

        Assert.Equal(Jpeg(), Inhalt(foto));
    }

    [Fact]
    public void Progressives_Jpeg_bleibt_vollstaendig()
    {
        var foto = Importiere("bild.jpg", MitSegmenten(ProgressivesJpeg(), Exif(1)));

        Assert.Equal(ProgressivesJpeg(), Inhalt(foto));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Gedrehtes_Foto_wird_aufgerichtet(int ausrichtung)
    {
        SKColor a = ObenLinks, b = ObenRechts, c = UntenLinks, d = UntenRechts;
        // Ecken nach dem Aufrichten: oben links, oben rechts, unten links, unten rechts.
        SKColor[] ecken = ausrichtung switch
        {
            2 => [b, a, d, c],
            3 => [d, c, b, a],
            4 => [c, d, a, b],
            5 => [a, c, b, d],
            6 => [c, a, d, b],
            7 => [d, b, c, a],
            _ => [b, d, a, c],
        };

        var foto = Importiere("bild.jpg", MitSegmenten(Jpeg(), Exif(ausrichtung)));

        using var bild = SKBitmap.Decode(Inhalt(foto));
        var quer = ausrichtung < 5;
        Assert.Equal(quer ? Breite : Hoehe, bild.Width);
        Assert.Equal(quer ? Hoehe : Breite, bild.Height);
        Farbe(ecken[0], bild.GetPixel(4, 4));
        Farbe(ecken[1], bild.GetPixel(bild.Width - 5, 4));
        Farbe(ecken[2], bild.GetPixel(4, bild.Height - 5));
        Farbe(ecken[3], bild.GetPixel(bild.Width - 5, bild.Height - 5));
        Assert.False(Enthaelt(Inhalt(foto), Geheim));
        Assert.False(Enthaelt(Inhalt(foto), "Exif"));
        Assert.Equal(Pruefsumme(Inhalt(foto)), foto.Sha256);
    }

    [Fact]
    public void Aufgerichtetes_Foto_behaelt_sein_Farbprofil()
    {
        using var p3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
        var quelle = Jpeg(p3);
        Assert.True(Enthaelt(quelle, "ICC_PROFILE"));

        var foto = Importiere("bild.jpg", MitSegmenten(quelle, Exif(6)));

        using var codec = SKCodec.Create(_fotos.Pfad(foto));
        Assert.True(Enthaelt(Inhalt(foto), "ICC_PROFILE"));
        Assert.False(codec.Info.ColorSpace!.IsSrgb);
    }

    [Fact]
    public void Png_verliert_Metadaten_und_behaelt_das_Bild()
    {
        var mitDaten = MitBloecken(Png(),
            Block("eXIf", Tiff(1)),
            Block("tEXt", System.Text.Encoding.Latin1.GetBytes("Comment\0" + Geheim)),
            Block("iTXt", System.Text.Encoding.Latin1.GetBytes("XML:com.adobe.xmp\0\0\0\0\0" + Geheim)),
            Block("zTXt", System.Text.Encoding.Latin1.GetBytes("Comment\0\0" + Geheim)),
            Block("tIME", [7, 234, 12, 26, 1, 2, 3]),
            Block("prVt", System.Text.Encoding.Latin1.GetBytes(Geheim)));

        var foto = Importiere("bild.png", [.. mitDaten, .. System.Text.Encoding.ASCII.GetBytes(Geheim)]);

        Assert.Equal(Png(), Inhalt(foto));
        Assert.EndsWith(".png", foto.Dateiname);
    }

    [Fact]
    public void Gedrehtes_Png_wird_als_aufgerichtetes_Jpeg_gespeichert()
    {
        var foto = Importiere("bild.png", MitBloecken(Png(), Block("eXIf", Tiff(6))));

        using var bild = SKBitmap.Decode(Inhalt(foto));
        Assert.EndsWith(".jpg", foto.Dateiname);
        Assert.Equal((Hoehe, Breite), (bild.Width, bild.Height));
        Farbe(UntenLinks, bild.GetPixel(4, 4));
        Assert.False(Enthaelt(Inhalt(foto), Geheim));
    }

    [Fact]
    public void Gedrehtes_durchsichtiges_Png_bekommt_weissen_Grund()
    {
        using var leer = new SKBitmap(new SKImageInfo(Breite, Hoehe, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        leer.Erase(SKColors.Transparent);
        for (var x = 0; x < 16; x++)
        for (var y = 0; y < 16; y++)
            leer.SetPixel(x, y, SKColors.Red);
        using var png = leer.Encode(SKEncodedImageFormat.Png, 100);

        var foto = Importiere("bild.png", MitBloecken(png.ToArray(), Block("eXIf", Tiff(3))));

        using var bild = SKBitmap.Decode(Inhalt(foto));
        Farbe(SKColors.White, bild.GetPixel(4, 4));
        Farbe(SKColors.Red, bild.GetPixel(Breite - 5, Hoehe - 5));
    }

    [Fact]
    public void Ausrichtung_hinter_dem_Bildende_zaehlt_nicht()
    {
        var foto = Importiere("bild.png", [.. Png(), .. Block("eXIf", Tiff(6))]);

        Assert.Equal(Png(), Inhalt(foto));
    }

    // Zwischen Bilddaten und Bildende stören solche Segmente beim Anzeigen nicht und fielen niemandem auf.
    [Theory]
    [InlineData(0x02)]
    [InlineData(0xC8)]
    [InlineData(0xF0)]
    [InlineData(0xFD)]
    public void Unbekannte_Segmente_fallen_weg(byte marke)
    {
        var foto = Importiere("bild.jpg", [.. Jpeg()[..^2], .. Segment(marke, Geheim), .. Jpeg()[^2..]]);

        Assert.Equal(Jpeg(), Inhalt(foto));
    }

    [Fact]
    public void Png_ohne_Metadaten_wird_unveraendert_kopiert()
    {
        var foto = Importiere("bild.png", Png());

        Assert.Equal(Png(), Inhalt(foto));
    }

    [Fact]
    public void Der_Inhalt_zaehlt_nicht_die_Endung()
    {
        var foto = Importiere("bild.jpg", Png());

        Assert.EndsWith(".png", foto.Dateiname);
    }

    [Fact]
    public void Falsches_Format()
    {
        var fehler = Assert.Throws<FotoFehler>(() => Importiere("text.jpg", "Das ist kein Bild."u8.ToArray()));

        Assert.Contains("JPEG", fehler.Message);
        NichtsUebrig();
    }

    [Theory]
    [InlineData("heic")]
    [InlineData("heix")]
    [InlineData("mif1")]
    public void HEIC_wird_mit_Hinweis_abgelehnt(string marke)
    {
        byte[] heic = [0, 0, 0, 24, .. System.Text.Encoding.ASCII.GetBytes("ftyp" + marke), 0, 0, 0, 0];

        var fehler = Assert.Throws<FotoFehler>(() => Importiere("bild.heic", heic));

        Assert.Contains("HEIC", fehler.Message);
        Assert.Contains("«Maximale Kompatibilität»", fehler.Message);
        NichtsUebrig();
    }

    public static TheoryData<string> BeschaedigteBilder => new(
        "leer", "jpeg-kopf", "jpeg-halb", "jpeg-ohne-ende", "jpeg-ohne-bilddaten", "jpeg-gedreht-halb",
        "png-kopf", "png-halb", "png-kaputt");

    [Theory]
    [MemberData(nameof(BeschaedigteBilder))]
    public void Beschaedigtes_Bild(string fall)
    {
        var gedreht = MitSegmenten(Jpeg(), Exif(6));
        var png = Png();
        byte[] daten = fall switch
        {
            "leer" => [],
            "jpeg-kopf" => [0xFF, 0xD8, 0xFF],
            "jpeg-halb" => Jpeg()[..(Jpeg().Length / 2)],
            "jpeg-ohne-ende" => Jpeg()[..^2],
            "jpeg-ohne-bilddaten" => [0xFF, 0xD8, 0xFF, 0xD9],
            "jpeg-gedreht-halb" => gedreht[..(gedreht.Length - 40)],
            "png-kopf" => png[..8],
            "png-halb" => png[..(png.Length / 2)],
            _ => [.. png[..45], .. new byte[png.Length - 57], .. png[^12..]],
        };

        Assert.Throws<FotoFehler>(() => Importiere("bild.jpg", daten));

        NichtsUebrig();
    }

    [Fact]
    public void Fehlende_Quelle()
    {
        Assert.Throws<FotoFehler>(() => _fotos.Importiere(_anlage, "s", _ordner.Datei("gibt-es-nicht.jpg")));

        NichtsUebrig();
    }

    [Fact]
    public void Nicht_speicherbares_Foto_wird_gemeldet()
    {
        File.WriteAllText(_ordner.Datei("fotos"), "eine Datei, wo der Ordner hin müsste");

        var fehler = Assert.Throws<FotoFehler>(() => Importiere("bild.jpg", Jpeg()));

        Assert.Contains("speichern", fehler.Message);
        Assert.Empty(_fotos.Fotos(_anlage));
    }

    [Fact]
    public void Unbekannte_Anlage_hinterlaesst_keine_Datei()
    {
        var quelle = Quelle("bild.jpg", Jpeg());

        Assert.Throws<AnlageUnbekannt>(() => _fotos.Importiere(Guid.NewGuid(), "s", quelle));

        NichtsUebrig();
    }

    [Fact]
    public void Fehler_der_Datenbank_ergibt_eine_Meldung_und_hinterlaesst_keine_Datei()
    {
        Testordner.Sql(_ordner.Datei(), "DROP TABLE fotos");

        var fehler = Assert.Throws<FotoFehler>(() => Importiere("bild.jpg", Jpeg()));

        Assert.Contains("Datenbank", fehler.Message);
        Assert.IsType<Microsoft.Data.Sqlite.SqliteException>(fehler.InnerException);
        Assert.Empty(Directory.GetFileSystemEntries(_ordner.Datei("fotos")));
    }

    [Fact]
    public void Gescheitertes_Aufraeumen_verdeckt_den_eigentlichen_Fehler_nicht()
    {
        var quelle = Quelle("bild.jpg", Jpeg());
        // Ein Ordner an Stelle der Datei lässt sich auf jedem System nicht als Datei löschen.
        _fotos.VorDemEintrag = pfad =>
        {
            File.Delete(pfad);
            Directory.CreateDirectory(pfad);
        };

        Assert.Throws<AnlageUnbekannt>(() => _fotos.Importiere(Guid.NewGuid(), "s", quelle));
    }

    // Die App lädt Vorschaubilder im Hintergrund. Unter Windows bliebe das Foto sonst liegen.
    [Fact]
    public void Loeschen_geht_auch_waehrend_das_Bild_offen_ist()
    {
        var foto = Importiere("a.jpg", Jpeg());

        using (var strom = FotoSpeicher.Oeffne(_fotos.Pfad(foto)))
        {
            _fotos.Loesche(foto.Id);
            Assert.NotEqual(-1, strom.ReadByte());
        }

        Assert.False(File.Exists(_fotos.Pfad(foto)));
    }

    [Fact]
    public void Loeschen_entfernt_Eintrag_und_Datei()
    {
        var weg = Importiere("a.jpg", Jpeg());
        var bleibt = Importiere("b.png", Png());

        _fotos.Loesche(weg.Id);
        _fotos.Loesche(weg.Id);

        Assert.Equal(bleibt, Assert.Single(_fotos.Fotos(_anlage)));
        Assert.False(File.Exists(_fotos.Pfad(weg)));
        Assert.True(File.Exists(_fotos.Pfad(bleibt)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fehlende_Datei_ist_beim_Loeschen_kein_Fehler(bool ganzerOrdner)
    {
        var einzeln = Importiere("a.jpg", Jpeg());
        var rest = Importiere("b.jpg", Jpeg());
        if (ganzerOrdner)
            Directory.Delete(_ordner.Datei("fotos"), recursive: true);
        else
            foreach (var foto in new[] { einzeln, rest })
                File.Delete(_fotos.Pfad(foto));

        _fotos.Loesche(einzeln.Id);
        _fotos.LoescheAlle(_anlage);

        Assert.Empty(_fotos.Fotos(_anlage));
    }

    [Fact]
    public void Nicht_loeschbare_Datei_wird_gemeldet_und_die_anderen_sind_weg()
    {
        var klemmt = Importiere("a.jpg", Jpeg());
        var andere = Importiere("b.jpg", Jpeg());
        // Ein Ordner unter dem Dateinamen lässt sich auf jedem System nicht als Datei löschen.
        File.Delete(_fotos.Pfad(klemmt));
        Directory.CreateDirectory(_fotos.Pfad(klemmt));

        var fehler = Assert.Throws<FotoFehler>(() => _fotos.LoescheAlle(_anlage));

        Assert.Contains(_fotos.Pfad(klemmt), fehler.Message);
        Assert.False(File.Exists(_fotos.Pfad(andere)));
        Assert.Empty(_fotos.Fotos(_anlage));
    }

    [Fact]
    public void Loeschen_der_Anlage_loescht_Fotos()
    {
        var andere = Guid.NewGuid();
        LegeAnlageAn(andere);
        var erstes = Importiere("a.jpg", Jpeg());
        var zweites = Importiere("b.png", Png());
        var fremdes = _fotos.Importiere(andere, "s", Quelle("c.jpg", Jpeg()));

        _fotos.LoescheAlle(_anlage);
        new AnlagenSpeicher(_db).Loesche(_anlage);

        Assert.Empty(_fotos.Fotos(_anlage));
        Assert.False(File.Exists(_fotos.Pfad(erstes)));
        Assert.False(File.Exists(_fotos.Pfad(zweites)));
        Assert.Equal(fremdes, Assert.Single(_fotos.Fotos(andere)));
        Assert.True(File.Exists(_fotos.Pfad(fremdes)));
    }

    private void LegeAnlageAn(Guid id) => new AnlagenSpeicher(_db).Speichere(new Anlage(id, "Testanlage", "Musterort",
        Anlagenart.Neu, new Eckdaten("modell", "batterie", 1, 1, null, false, false), "", "", "",
        DateTimeOffset.UnixEpoch));

    private string Quelle(string name, byte[] daten)
    {
        var pfad = _ordner.Datei(name);
        File.WriteAllBytes(pfad, daten);
        return pfad;
    }

    private Foto Importiere(string name, byte[] daten) => _fotos.Importiere(_anlage, "s", Quelle(name, daten));

    private byte[] Inhalt(Foto foto) => File.ReadAllBytes(_fotos.Pfad(foto));

    private static string Pruefsumme(byte[] daten) => Convert.ToHexStringLower(SHA256.HashData(daten));

    private void NichtsUebrig()
    {
        Assert.Empty(_fotos.Fotos(_anlage));
        var ordner = _ordner.Datei("fotos");
        Assert.True(!Directory.Exists(ordner) || Directory.GetFileSystemEntries(ordner).Length == 0);
    }

    private static void Farbe(SKColor soll, SKColor ist) => Assert.True(
        Math.Abs(soll.Red - ist.Red) < 40 && Math.Abs(soll.Green - ist.Green) < 40 && Math.Abs(soll.Blue - ist.Blue) < 40,
        $"erwartet {soll}, ist {ist}");
}
