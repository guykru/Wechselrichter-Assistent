using MigraDoc.Rendering;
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
        renderer.PdfDocument.Info.CreationDate = daten.Erstellt.DateTime;
        renderer.PdfDocument.Save(ziel, closeStream: false);
    }

    /// <summary>Warum dieses Foto im PDF fehlen wird, null wenn die Datei unverändert da ist.</summary>
    public static string? Fotofehler(Foto foto, string? pfad) => Fotobild.Lies(foto, pfad).Fehler;

    public static string Dateiname(ProtokollDaten daten) => Protokoll.Dateiname.Fuer(daten);
}
