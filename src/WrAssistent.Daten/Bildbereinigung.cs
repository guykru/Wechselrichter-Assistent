using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace WrAssistent.Daten;

/// <summary>
/// Macht aus einem Foto eines ohne Standort und andere Metadaten. Was zum Darstellen nötig ist, steht auf
/// einer Liste; alles Übrige fällt weg, auch Daten hinter dem Bildende.
/// </summary>
internal static class Bildbereinigung
{
    private const int JpegQualitaet = 95;

    private static ReadOnlySpan<byte> PngSignatur => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly HashSet<string> PngDarstellung =
    [
        "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "sBIT", "cICP", "mDCv", "cLLi",
        "bKGD", "pHYs", "hIST", "sPLT", "acTL", "fcTL", "fdAT",
    ];

    private static readonly HashSet<string> HeifMarken = ["heic", "heix", "heim", "heis", "hevc", "hevx", "mif1", "msf1"];

    /// <summary>
    /// Ohne Metadaten sind es dieselben Bytes wie vorher. Ein liegend gespeichertes Foto wird aufgerichtet
    /// und als JPEG neu kodiert, sonst bleiben die Bilddaten unangetastet.
    /// </summary>
    public static (byte[] Daten, string Endung) Bereinige(byte[] daten)
    {
        var jpeg = daten.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);
        if (!jpeg && !daten.AsSpan().StartsWith(PngSignatur))
            throw Falsch(daten);

        // Die Ausrichtung steht in den Metadaten, also vor dem Entfernen lesen.
        var ausrichtung = jpeg ? AusrichtungJpeg(daten) : AusrichtungPng(daten);
        var ergebnis = jpeg ? OhneMetadatenJpeg(daten) : OhneMetadatenPng(daten);
        if (ausrichtung == SKEncodedOrigin.TopLeft)
        {
            using var geprueft = Dekodiere(ergebnis);
            return (ergebnis, jpeg ? ".jpg" : ".png");
        }

        var aufgerichtet = OhneMetadatenJpeg(Aufgerichtet(ergebnis, ausrichtung));
        using var kontrolle = Dekodiere(aufgerichtet);
        return (aufgerichtet, ".jpg");
    }

    private static byte[] OhneMetadatenJpeg(byte[] daten)
    {
        var ziel = new MemoryStream(daten.Length);
        ziel.Write(daten, 0, 2); // Bildanfang
        var i = 2;
        while (true)
        {
            var anfang = i;
            if (i >= daten.Length || daten[i] != 0xFF)
                throw Beschaedigt();
            while (i < daten.Length && daten[i] == 0xFF)
                i++;
            if (i >= daten.Length)
                throw Beschaedigt();
            var marke = daten[i++];

            if (marke is 0x00 or 0xD8) // keine Marke, oder ein zweiter Bildanfang mitten im Bild
                throw Beschaedigt();

            if (marke == 0xD9) // Bildende
            {
                ziel.Write(daten, anfang, i - anfang);
                return ziel.ToArray();
            }

            if (marke is not (0x01 or (>= 0xD0 and <= 0xD7)))
            {
                if (i + 2 > daten.Length)
                    throw Beschaedigt();
                var laenge = BinaryPrimitives.ReadUInt16BigEndian(daten.AsSpan(i));
                if (laenge < 2 || i + laenge > daten.Length)
                    throw Beschaedigt();
                var inhalt = daten.AsSpan(i + 2, laenge - 2);
                i += laenge;
                if (!IstDarstellung(marke, inhalt))
                    continue;
                if (marke == 0xDA) // Bilddaten: bis zur nächsten echten Marke
                    i = EndeDerBilddaten(daten, i);
            }

            ziel.Write(daten, anfang, i - anfang);
        }
    }

    // Behalten wird nur, was zum Bild gehört. Kommentare, übrige APP-Segmente und reservierte Marken fallen weg.
    private static bool IstDarstellung(byte marke, ReadOnlySpan<byte> inhalt) => marke switch
    {
        0xE0 => inhalt.StartsWith("JFIF\0"u8),
        0xE2 => inhalt.StartsWith("ICC_PROFILE\0"u8), // Farbprofil
        0xEE => inhalt.StartsWith("Adobe"u8),         // Farbangabe
        0xC8 => false,                                // reserviert
        // Rahmen, Huffman- und Arithmetiktabellen (C0 bis CF), dann SOS, DQT, DNL, DRI, DHP und EXP.
        _ => marke is (>= 0xC0 and <= 0xCF) or (>= 0xDA and <= 0xDF),
    };

    private static int EndeDerBilddaten(byte[] daten, int ab)
    {
        for (var i = ab; i + 1 < daten.Length; i++)
        {
            // FF 00 ist ein Datenbyte, D0 bis D7 sind Wiederanlaufmarken, FF FF ist Füllung.
            if (daten[i] == 0xFF && daten[i + 1] is not (0x00 or 0xFF or (>= 0xD0 and <= 0xD7)))
                return i;
        }
        throw Beschaedigt();
    }

    private static byte[] OhneMetadatenPng(byte[] daten)
    {
        var ziel = new MemoryStream(daten.Length);
        ziel.Write(PngSignatur);
        var i = PngSignatur.Length;
        while (i + 12 <= daten.Length)
        {
            var laenge = BinaryPrimitives.ReadUInt32BigEndian(daten.AsSpan(i));
            if (laenge > daten.Length - i - 12)
                break;
            var ganz = (int)laenge + 12;
            var typ = Encoding.ASCII.GetString(daten, i + 4, 4);
            if (PngDarstellung.Contains(typ))
                ziel.Write(daten, i, ganz);
            if (typ == "IEND")
                return ziel.ToArray();
            i += ganz;
        }
        throw Beschaedigt();
    }

    private static SKEncodedOrigin AusrichtungJpeg(byte[] daten)
    {
        using var kopie = SKData.CreateCopy(daten);
        using var codec = SKCodec.Create(kopie) ?? throw Beschaedigt();
        return codec.EncodedOrigin;
    }

    // Skia liest die Ausrichtung nur bei JPEG. Bei PNG steht sie im Block eXIf, als TIFF wie in Exif.
    private static SKEncodedOrigin AusrichtungPng(byte[] daten)
    {
        for (var i = PngSignatur.Length; i + 12 <= daten.Length;)
        {
            var laenge = BinaryPrimitives.ReadUInt32BigEndian(daten.AsSpan(i));
            if (laenge > daten.Length - i - 12)
                break;
            if (daten.AsSpan(i + 4, 4).SequenceEqual("eXIf"u8))
                return AusrichtungTiff(daten.AsSpan(i + 8, (int)laenge));
            if (daten.AsSpan(i + 4, 4).SequenceEqual("IEND"u8))
                break;
            i += (int)laenge + 12;
        }
        return SKEncodedOrigin.TopLeft;
    }

    // Sucht die Marke 0x0112 im ersten Verzeichnis. Unlesbares gilt als «nicht gedreht».
    private static SKEncodedOrigin AusrichtungTiff(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8 || !(tiff.StartsWith("II"u8) || tiff.StartsWith("MM"u8)))
            return SKEncodedOrigin.TopLeft;
        var klein = tiff[0] == 'I';

        static ushort Kurz(ReadOnlySpan<byte> s, bool klein) =>
            klein ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);

        long verzeichnis = klein
            ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..])
            : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (verzeichnis > tiff.Length - 2)
            return SKEncodedOrigin.TopLeft;
        var anzahl = Kurz(tiff[(int)verzeichnis..], klein);
        for (var i = (int)verzeichnis + 2; anzahl > 0 && i + 12 <= tiff.Length; anzahl--, i += 12)
        {
            if (Kurz(tiff[i..], klein) == 0x0112)
            {
                var wert = Kurz(tiff[(i + 8)..], klein);
                return wert is >= 1 and <= 8 ? (SKEncodedOrigin)wert : SKEncodedOrigin.TopLeft;
            }
        }
        return SKEncodedOrigin.TopLeft;
    }

    // SKBitmap.Decode nähme auch ein abgebrochenes Bild an, deshalb wird das Ergebnis des Codecs geprüft.
    private static SKBitmap Dekodiere(byte[] daten)
    {
        using var kopie = SKData.CreateCopy(daten);
        using var codec = SKCodec.Create(kopie) ?? throw Beschaedigt();
        var bild = new SKBitmap();
        if (bild.TryAllocPixels(codec.Info.WithColorType(SKColorType.Rgba8888))
            && codec.GetPixels(bild.Info, bild.GetPixels()) == SKCodecResult.Success)
            return bild;
        bild.Dispose();
        throw Beschaedigt();
    }

    private static byte[] Aufgerichtet(byte[] daten, SKEncodedOrigin ausrichtung)
    {
        using var quelle = Dekodiere(daten);
        int b = quelle.Width, h = quelle.Height;
        var quer = ausrichtung is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        // x' = m0*x + m1*y + m2, y' = m3*x + m4*y + m5
        var matrix = ausrichtung switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, b, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, b, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, b, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, b, 0, 0, 1),
            _ => SKMatrix.Identity,
        };

        var info = quelle.Info.WithSize(quer ? h : b, quer ? b : h).WithAlphaType(SKAlphaType.Premul);
        using var ziel = new SKBitmap();
        if (!ziel.TryAllocPixels(info))
            throw new FotoFehler("Das Foto ist zu gross, um es aufzurichten.");
        using (var flaeche = new SKCanvas(ziel))
        {
            flaeche.Clear(SKColors.White); // JPEG kennt keine Durchsichtigkeit.
            flaeche.SetMatrix(matrix);
            flaeche.DrawBitmap(quelle, 0, 0);
        }

        using var jpeg = ziel.Encode(SKEncodedImageFormat.Jpeg, JpegQualitaet) ?? throw Beschaedigt();
        return jpeg.ToArray();
    }

    private static FotoFehler Falsch(byte[] daten)
    {
        var heif = daten.Length >= 12 && daten.AsSpan(4, 4).SequenceEqual("ftyp"u8)
            && HeifMarken.Contains(Encoding.ASCII.GetString(daten, 8, 4));
        return new FotoFehler(heif
            ? "Das Foto liegt im Format HEIC vor, das die App nicht lesen kann. Am iPhone unter Einstellungen, " +
              "Kamera, Formate «Maximale Kompatibilität» wählen oder das Foto als JPEG exportieren."
            : "Die Datei ist kein Foto im Format JPEG oder PNG.");
    }

    private static FotoFehler Beschaedigt() => new("Das Foto ist beschädigt und lässt sich nicht lesen.");
}
