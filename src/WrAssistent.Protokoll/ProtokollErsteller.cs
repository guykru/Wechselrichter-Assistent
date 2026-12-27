using WrAssistent.Daten;

namespace WrAssistent.Protokoll;

/// <summary>
/// Schreibt das Einstellprotokoll oder den Prüfbericht als PDF: Kopf, offene Punkte und Hinweise,
/// Werte, abgelehnte Vorschläge, Bemerkung, Fotos. Regelversion und Seitenzahl stehen unten.
/// </summary>
public class ProtokollErsteller
{
    public void Schreibe(ProtokollDaten daten, Stream ziel) =>
        Pdfausgabe.Schreibe(new Bericht(daten).Baue(), daten.Demo, daten.Erstellt, ziel);

    /// <summary>Warum dieses Foto im PDF fehlen wird, null wenn die Datei unverändert da ist.</summary>
    public static string? Fotofehler(Foto foto, string? pfad) => Fotobild.Lies(foto, pfad).Fehler;

    public static string Dateiname(ProtokollDaten daten) => Protokoll.Dateiname.Fuer(daten);
}
