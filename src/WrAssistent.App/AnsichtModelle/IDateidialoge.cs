namespace WrAssistent.App.AnsichtModelle;

/// <summary>Fragt nach Dateien und Ordnern. Null heisst abgebrochen.</summary>
public interface IDateidialoge
{
    Task<string?> SpeicherePdf(string titel, string dateiname);

    Task<string?> WaehleOrdner(string titel);

    Task<string?> WaehleSicherung();
}
