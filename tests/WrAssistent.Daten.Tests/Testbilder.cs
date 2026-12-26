using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace WrAssistent.Daten.Tests;

// Erfundene Bilder mit von Hand gebauten Metadaten; keine echten Fotos.
internal static class Testbilder
{
    // Steht in jedem Metadatenblock. Nach dem Import darf es nirgends mehr vorkommen.
    public const string Geheim = "GEHEIMER-STANDORT";

    public const int Breite = 48;
    public const int Hoehe = 32;

    // Vier Felder, damit sich jede Drehung und Spiegelung unterscheiden lässt.
    public static readonly SKColor ObenLinks = SKColors.Red;
    public static readonly SKColor ObenRechts = SKColors.Lime;
    public static readonly SKColor UntenLinks = SKColors.Blue;
    public static readonly SKColor UntenRechts = SKColors.White;

    public static byte[] Jpeg(SKColorSpace? farbraum = null) => Kodiere(SKEncodedImageFormat.Jpeg, farbraum);

    public static byte[] Png() => Kodiere(SKEncodedImageFormat.Png, null);

    // 16 x 16 Pixel mit mehreren Durchgängen und Wiederanlaufmarken; das kann Skia nicht selbst kodieren.
    public static byte[] ProgressivesJpeg() => Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDABALDA4MChAODQ4SERATGCgaGBYWGDEjJR0oOjM9PDkzODdASFxOQERXRTc4UG1RV19i" +
        "Z2hnPk1xeXBkeFxlZ2P/2wBDARESEhgVGC8aGi9jQjhCY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2NjY2Nj" +
        "Y2NjY2NjY2P/wgARCAAQABADASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAQD/xAAUAQEAAAAAAAAAAAAAAAAAAAAA/90A" +
        "BAAB/9oADAMBAAIQAxAAAAElP//EABgQAAMBAQAAAAAAAAAAAAAAAAECIRES/9oACAEBAAEFAsCr/9Cc/wD/0bv/0qW//8QAFBEB" +
        "AAAAAAAAAAAAAAAAAAAAAP/aAAgBAwEBPwF//8QAFREBAQAAAAAAAAAAAAAAAAAAAGH/2gAIAQIBAT8Bj//EAB0QAAEDBQEAAAAA" +
        "AAAAAAAAAAARIUEBAlGRkqH/2gAIAQEABj8CjlD/0I2f/9FvKn//0pbNqn//xAAdEAACAgEFAAAAAAAAAAAAAAABEQAhcTFhgZHB" +
        "/9oACAEBAAE/IQwQjS1dz//QFibBif/R3XD7P//SICb5Gf/aAAwDAQACAAMAAAAQM//EABkRAAEFAAAAAAAAAAAAAAAAAABxgZHB" +
        "8P/aAAgBAwEBPxBc1Qf/xAAZEQABBQAAAAAAAAAAAAAAAAAAARFBgfD/2gAIAQIBAT8QeF5D/8QAHhABAAICAgMBAAAAAAAAAAAA" +
        "AREhADFBUWGBkeH/2gAIAQEAAT8QmGagTd6V4nXWf//Qj4tAe+J2nTn/0WmkAhVNbCx+Z//SIg1ACSeGgNfN5//Z");

    /// <summary>Fügt die Segmente direkt nach dem Bildanfang ein, wo die Kamera sie ablegt.</summary>
    public static byte[] MitSegmenten(byte[] jpeg, params byte[][] segmente) =>
        [.. jpeg[..2], .. segmente.SelectMany(s => s), .. jpeg[2..]];

    public static byte[] Segment(byte marke, byte[] inhalt)
    {
        var laenge = inhalt.Length + 2;
        return [0xFF, marke, (byte)(laenge >> 8), (byte)laenge, .. inhalt];
    }

    public static byte[] Segment(byte marke, string inhalt) => Segment(marke, Encoding.Latin1.GetBytes(inhalt));

    public static byte[] Exif(int ausrichtung) => Segment(0xE1, [.. "Exif\0\0"u8, .. Tiff(ausrichtung)]);

    // TIFF, little endian: IFD0 mit Ausrichtung und Verweis auf ein GPS-Verzeichnis.
    public static byte[] Tiff(int ausrichtung)
    {
        var text = Encoding.ASCII.GetBytes(Geheim + "\0");
        const int gpsIfd = 8 + 2 + 2 * 12 + 4;
        const int textAb = gpsIfd + 2 + 12 + 4;
        var t = new byte[textAb + text.Length];
        "II"u8.CopyTo(t);
        Kurz(2, 42);
        Lang(4, 8);
        Kurz(8, 2);
        Eintrag(10, 0x0112, 3, 1, ausrichtung); // Ausrichtung
        Eintrag(22, 0x8825, 4, 1, gpsIfd);      // GPS-Verzeichnis
        Kurz(gpsIfd, 1);
        Eintrag(gpsIfd + 2, 0x001B, 2, text.Length, textAb); // GPSProcessingMethod
        text.CopyTo(t, textAb);
        return t;

        void Kurz(int ab, int wert) => BinaryPrimitives.WriteUInt16LittleEndian(t.AsSpan(ab), (ushort)wert);
        void Lang(int ab, int wert) => BinaryPrimitives.WriteInt32LittleEndian(t.AsSpan(ab), wert);
        void Eintrag(int ab, int marke, int typ, int anzahl, int wert)
        {
            Kurz(ab, marke);
            Kurz(ab + 2, typ);
            Lang(ab + 4, anzahl);
            Lang(ab + 8, wert);
        }
    }

    /// <summary>Fügt die Blöcke nach IHDR ein.</summary>
    public static byte[] MitBloecken(byte[] png, params byte[][] bloecke)
    {
        const int nachKopf = 8 + 25;
        return [.. png[..nachKopf], .. bloecke.SelectMany(b => b), .. png[nachKopf..]];
    }

    public static byte[] Block(string typ, byte[] inhalt)
    {
        var block = new byte[inhalt.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(block, inhalt.Length);
        Encoding.ASCII.GetBytes(typ).CopyTo(block, 4);
        inhalt.CopyTo(block, 8);
        var crc = uint.MaxValue;
        foreach (var b in block.AsSpan(4, inhalt.Length + 4))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (crc >> 1) ^ (0xEDB88320 & (uint)-(int)(crc & 1));
        }
        BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(inhalt.Length + 8), ~crc);
        return block;
    }

    public static bool Enthaelt(byte[] daten, string text) =>
        daten.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;

    private static byte[] Kodiere(SKEncodedImageFormat format, SKColorSpace? farbraum)
    {
        using var bild = new SKBitmap(new SKImageInfo(Breite, Hoehe, SKColorType.Rgba8888, SKAlphaType.Opaque, farbraum));
        for (var y = 0; y < Hoehe; y++)
        for (var x = 0; x < Breite; x++)
            bild.SetPixel(x, y, y < Hoehe / 2
                ? x < Breite / 2 ? ObenLinks : ObenRechts
                : x < Breite / 2 ? UntenLinks : UntenRechts);
        using var daten = bild.Encode(format, 100);
        return daten.ToArray();
    }
}
