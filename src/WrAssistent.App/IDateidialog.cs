namespace WrAssistent.App;

/// <summary>
/// Die Dateifenster von Windows. Die Ansicht gibt sie dem Modell mit, Tests setzen einen Ersatz ein.
/// </summary>
public interface IDateidialog
{
    /// <summary>Pfade der gewählten Fotos, leer beim Abbrechen.</summary>
    Task<IReadOnlyList<string>> WaehleFotos();

    /// <summary>Wohin das PDF soll, null beim Abbrechen.</summary>
    Task<string?> WaehlePdfZiel(string dateiname);

    /// <summary>Öffnet eine Datei im zugehörigen Programm. Falsch, wenn es keines gibt.</summary>
    Task<bool> Oeffne(string pfad);
}
