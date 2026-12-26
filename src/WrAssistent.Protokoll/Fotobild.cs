using System.Security.Cryptography;
using SkiaSharp;
using WrAssistent.Daten;

namespace WrAssistent.Protokoll;

// Ein Foto, wie es ins PDF kommt: verkleinert als JPEG. Ohne Daten sagt Fehler, warum es fehlt.
internal sealed record Fotobild(byte[]? Daten, int Breite, int Hoehe, string? Fehler)
{
    // Reicht für rund 500 dpi bei der Grösse im PDF und hält die Datei klein.
    private const int LaengsteSeite = 1600;

    public static Fotobild Lade(Foto foto, string? pfad)
    {
        var (daten, fehler) = Lies(foto, pfad);
        return daten is null ? Mangel(fehler!)
            : Verkleinere(daten) ?? Mangel("Die Datei ist beschädigt und lässt sich nicht darstellen.");
    }

    // Die unveränderte Datei, oder warum es sie nicht mehr gibt.
    public static (byte[]? Daten, string? Fehler) Lies(Foto foto, string? pfad)
    {
        if (pfad is null)
            return (null, "Die Datei fehlt.");

        byte[] daten;
        try
        {
            daten = File.ReadAllBytes(pfad);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return (null, "Die Datei fehlt.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (null, "Die Datei lässt sich nicht lesen.");
        }

        // Stimmt die Prüfsumme nicht, ist es nicht mehr das aufgenommene Foto.
        return string.Equals(Convert.ToHexStringLower(SHA256.HashData(daten)), foto.Sha256,
            StringComparison.OrdinalIgnoreCase)
            ? (daten, null)
            : (null, "Die Datei ist beschädigt oder wurde verändert.");
    }

    private static Fotobild Mangel(string fehler) => new(null, 0, 0, fehler);

    private static Fotobild? Verkleinere(byte[] daten)
    {
        using var kopie = SKData.CreateCopy(daten);
        using var codec = SKCodec.Create(kopie);
        if (codec is null)
            return null;
        using var quelle = new SKBitmap();
        if (!quelle.TryAllocPixels(codec.Info.WithColorType(SKColorType.Rgba8888).WithAlphaType(SKAlphaType.Premul))
            || codec.GetPixels(quelle.Info, quelle.GetPixels()) != SKCodecResult.Success)
            return null;

        var faktor = Math.Min(1.0, (double)LaengsteSeite / Math.Max(quelle.Width, quelle.Height));
        var breite = Math.Max(1, (int)Math.Round(quelle.Width * faktor));
        var hoehe = Math.Max(1, (int)Math.Round(quelle.Height * faktor));

        using var klein = quelle.Resize(quelle.Info.WithSize(breite, hoehe),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        if (klein is null)
            return null;
        using var ziel = new SKBitmap(klein.Info);
        using (var flaeche = new SKCanvas(ziel))
        {
            flaeche.Clear(SKColors.White); // JPEG kennt keine Durchsichtigkeit.
            flaeche.DrawBitmap(klein, 0, 0);
        }

        using var jpeg = ziel.Encode(SKEncodedImageFormat.Jpeg, 85);
        return jpeg is null ? null : new Fotobild(jpeg.ToArray(), breite, hoehe, null);
    }
}
