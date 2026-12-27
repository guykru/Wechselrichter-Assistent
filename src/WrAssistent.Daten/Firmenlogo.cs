using SkiaSharp;

namespace WrAssistent.Daten;

/// <summary>Macht aus einer Bilddatei ein kleines PNG auf weissem Grund, ohne Metadaten.</summary>
public static class Firmenlogo
{
    // Reicht auf dem Papier für rund 370 dpi.
    private const int LaengsteSeite = 800;
    private const long HoechstensBytes = 20 * 1024 * 1024;
    private const long HoechstensPixel = 60_000_000;

    /// <exception cref="FotoFehler">Die Datei fehlt oder ist kein brauchbares Bild.</exception>
    public static byte[] Lies(string pfad)
    {
        byte[] daten;
        try
        {
            if (new FileInfo(pfad).Length > HoechstensBytes)
                throw ZuGross();
            daten = File.ReadAllBytes(pfad);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new FotoFehler("Die Datei lässt sich nicht lesen.");
        }

        using (var strom = new MemoryStream(daten))
        using (var codec = SKCodec.Create(strom))
        {
            if (codec is null)
                throw KeinBild();
            if ((long)codec.Info.Width * codec.Info.Height > HoechstensPixel)
                throw ZuGross();
        }

        try
        {
            // Richtet auch ein liegend gespeichertes Bild auf.
            daten = Bildbereinigung.Bereinige(daten).Daten;
        }
        catch (FotoFehler)
        {
            throw KeinBild();
        }

        using var quelle = SKBitmap.Decode(daten) ?? throw KeinBild();
        var faktor = Math.Min(1.0, (double)LaengsteSeite / Math.Max(quelle.Width, quelle.Height));
        var breite = Math.Max(1, (int)Math.Round(quelle.Width * faktor));
        var hoehe = Math.Max(1, (int)Math.Round(quelle.Height * faktor));
        using var ziel = new SKBitmap(new SKImageInfo(breite, hoehe, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var flaeche = new SKCanvas(ziel))
        using (var klein = quelle.Resize(new SKSizeI(breite, hoehe), new SKSamplingOptions(SKCubicResampler.Mitchell))
                   ?? throw KeinBild())
        {
            flaeche.Clear(SKColors.White);
            flaeche.DrawBitmap(klein, 0, 0);
        }

        using var png = ziel.Encode(SKEncodedImageFormat.Png, 100) ?? throw KeinBild();
        return png.ToArray();
    }

    private static FotoFehler KeinBild() => new("Die Datei ist kein lesbares Bild im Format PNG oder JPEG.");

    private static FotoFehler ZuGross() => new("Das Bild ist zu gross. Nimm eine kleinere Datei.");
}
