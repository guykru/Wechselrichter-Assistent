using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Tests;

// Antwortet sofort mit dem, was der Test vorgibt. Null heisst abgebrochen.
public sealed class Testdialoge : IDateidialoge
{
    public string? Pdf { get; set; }

    public string? Ordner { get; set; }

    public string? Sicherung { get; set; }

    public string? Vorschlag { get; private set; }

    public Task<string?> SpeicherePdf(string titel, string dateiname)
    {
        Vorschlag = dateiname;
        return Task.FromResult(Pdf);
    }

    public Task<string?> WaehleOrdner(string titel) => Task.FromResult(Ordner);

    public Task<string?> WaehleSicherung() => Task.FromResult(Sicherung);
}
