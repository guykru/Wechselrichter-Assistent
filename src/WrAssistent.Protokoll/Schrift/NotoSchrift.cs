using PdfSharp.Fonts;
using SkiaSharp;

namespace WrAssistent.Protokoll.Schrift;

/// <summary>
/// Die eingebettete Noto Sans (OFL, siehe OFL.txt). Sie ersetzt jede angeforderte Schriftfamilie,
/// so kommt nie eine Schrift des Rechners ins PDF.
/// </summary>
internal sealed class NotoSchrift : IFontResolver
{
    public const string Familie = "Noto Sans";

    private const string Normal = "NotoSans-Regular";
    private const string Fett = "NotoSans-Bold";

    // Sagt, für welche Zeichen die Schrift eine Glyphe hat. Beide Schnitte decken dasselbe ab.
    private static readonly SKFont Zeichenvorrat = LadeZeichenvorrat();

    // PDFsharp erlaubt das Setzen nur, bevor die erste Schrift gebraucht wird.
    static NotoSchrift() => GlobalFontSettings.FontResolver = new NotoSchrift();

    /// <summary>Muss vor dem ersten PDF aufgerufen sein. Die Arbeit macht der statische Konstruktor.</summary>
    public static void Anmelden()
    {
    }

    public static bool Kennt(int zeichen)
    {
        lock (Zeichenvorrat)
            return Zeichenvorrat.ContainsGlyph(zeichen);
    }

    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? Fett : Normal, mustSimulateBold: false, mustSimulateItalic: italic);

    public byte[] GetFont(string faceName) => Lade(faceName);

    private static byte[] Lade(string name)
    {
        using var quelle = typeof(NotoSchrift).Assembly.GetManifestResourceStream(name + ".ttf")
            ?? throw new InvalidOperationException($"Die eingebettete Schrift {name} fehlt.");
        var ziel = new MemoryStream();
        quelle.CopyTo(ziel);
        return ziel.ToArray();
    }

    private static SKFont LadeZeichenvorrat()
    {
        using var daten = SKData.CreateCopy(Lade(Normal));
        return new SKFont(SKTypeface.FromData(daten));
    }
}
