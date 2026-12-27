using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using WrAssistent.Protokoll.Schrift;

namespace WrAssistent.Protokoll;

// Macht aus dem fertigen Dokument das PDF.
internal static class Pdfausgabe
{
    public static void Schreibe(Document dokument, bool demo, DateTimeOffset erstellt, Stream ziel)
    {
        NotoSchrift.Anmelden();
        var renderer = new PdfDocumentRenderer { Document = dokument };
        renderer.RenderDocument();
        if (demo)
            StempleDemo(renderer.PdfDocument);
        renderer.PdfDocument.Info.CreationDate = erstellt.DateTime;
        renderer.PdfDocument.Save(ziel, closeStream: false);
    }

    // Gross und schräg über jede Seite, hell genug, dass der Text darunter lesbar bleibt.
    private static void StempleDemo(PdfDocument pdf)
    {
        var schrift = new XFont(NotoSchrift.Familie, 150, XFontStyleEx.Bold);
        var farbe = new XSolidBrush(XColor.FromArgb(40, 179, 48, 26));
        foreach (var seite in pdf.Pages)
        {
            using var flaeche = XGraphics.FromPdfPage(seite, XGraphicsPdfPageOptions.Append);
            var mitte = new XPoint(seite.Width.Point / 2, seite.Height.Point / 2);
            flaeche.RotateAtTransform(-50, mitte);
            flaeche.DrawString("DEMO", schrift, farbe, mitte, XStringFormats.Center);
        }
    }
}
