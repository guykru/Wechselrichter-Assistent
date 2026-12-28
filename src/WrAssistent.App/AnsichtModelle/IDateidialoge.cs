namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Die Dateifenster des Betriebssystems, über <see cref="HauptModell.Dialoge"/>. Null heisst abgebrochen.
/// </summary>
public interface IDateidialoge
{
    Task<string?> SpeicherePdf(string titel, string dateiname);

    Task<string?> SpeichereText(string titel, string dateiname);

    Task<string?> WaehleOrdner(string titel);

    Task<string?> WaehleSicherung();

    /// <summary>Ein Bild als PNG oder JPEG.</summary>
    Task<string?> WaehleLogo();

    /// <summary>Pfade der gewählten Fotos, leer beim Abbrechen.</summary>
    Task<IReadOnlyList<string>> WaehleFotos();

    /// <summary>Öffnet eine Datei im zugehörigen Programm. Falsch, wenn es keines gibt.</summary>
    Task<bool> Oeffne(string pfad);

    /// <summary>Öffnet eine Adresse des Betriebssystems, etwa eine Seite der Einstellungen oder das E-Mail-Programm. Nie eine
    /// Seite im Internet.</summary>
    Task<bool> OeffneAdresse(Uri adresse);

    /// <summary>Legt einen Text in die Zwischenablage.</summary>
    Task Kopiere(string text);
}
