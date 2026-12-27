namespace WrAssistent.Protokoll;

/// <summary>
/// Schreibt den Bericht einer Jahreskontrolle als PDF: Kopf, Ergebnis, Änderungen, Einstellungen, Zustand des
/// Geräts, Zähler und was am Gerät angesehen wurde.
/// </summary>
public class KontrollberichtErsteller
{
    public void Schreibe(KontrollDaten daten, Stream ziel) =>
        Pdfausgabe.Schreibe(new Kontrollbericht(daten).Baue(), daten.Demo, daten.Erstellt, ziel);

    public static string Dateiname(KontrollDaten daten) => Protokoll.Dateiname.Fuer("Kontrollbericht",
        daten.Anlage.Name, daten.Kunde, daten.Erstellt, daten.Namensform, daten.Demo);
}
