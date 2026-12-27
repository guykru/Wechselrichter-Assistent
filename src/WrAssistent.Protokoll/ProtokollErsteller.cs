using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using WrAssistent.Daten;
using WrAssistent.Protokoll.Schrift;

namespace WrAssistent.Protokoll;

/// <summary>
/// Schreibt das Einstellprotokoll oder den Prüfbericht als PDF: Kopf, offene Punkte und Hinweise,
/// Werte, abgelehnte Vorschläge, Bemerkung, Fotos. Regelversion und Seitenzahl stehen unten.
/// </summary>
public class ProtokollErsteller
{
    public void Schreibe(ProtokollDaten daten, Stream ziel)
    {
        NotoSchrift.Anmelden();
        var renderer = new PdfDocumentRenderer { Document = new Bericht(daten).Baue() };
        renderer.RenderDocument();
        if (daten.Demo)
            StempleDemo(renderer.PdfDocument);
        renderer.PdfDocument.Info.CreationDate = daten.Erstellt.DateTime;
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

    /// <summary>Warum dieses Foto im PDF fehlen wird, null wenn die Datei unverändert da ist.</summary>
    public static string? Fotofehler(Foto foto, string? pfad) => Fotobild.Lies(foto, pfad).Fehler;

    public static string Dateiname(ProtokollDaten daten) => Protokoll.Dateiname.Fuer(daten);
}
