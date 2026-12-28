using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Tests;

// Antwortet sofort mit dem, was der Test vorgibt. Null heisst abgebrochen.
public sealed class Testdialoge : IDateidialoge
{
    public string? Pdf { get; set; }

    public string? Ordner { get; set; }

    public Exception? Wirft { get; init; }

    public string? Sicherung { get; set; }

    public string? Vorschlag { get; private set; }

    public string? Titel { get; private set; }

    public string? Logo { get; set; }

    public Task<string?> WaehleLogo() => Task.FromResult(Logo);

    public Task<string?> SpeicherePdf(string titel, string dateiname)
    {
        Vorschlag = dateiname;
        Titel = titel;
        return Task.FromResult(Pdf);
    }

    public string? Text { get; set; }

    public IReadOnlyList<string> Fotos { get; init; } = [];

    public string? Geoeffnet { get; private set; }

    public Task<string?> SpeichereText(string titel, string dateiname) => Task.FromResult(Text);

    /// <summary>Wie ein Dateifenster, das Windows nicht öffnen kann.</summary>
    public bool Defekt { get; init; }

    public Task<IReadOnlyList<string>> WaehleFotos() =>
        Defekt ? Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("Testfehler")) : Task.FromResult(Fotos);

    public Task<bool> Oeffne(string pfad)
    {
        Geoeffnet = pfad;
        return Task.FromResult(true);
    }

    public Task<bool> OeffneAdresse(Uri adresse)
    {
        Geoeffnet = HatProgramm ? adresse.AbsoluteUri : null;
        return Task.FromResult(HatProgramm);
    }

    public string? Kopiert { get; private set; }

    /// <summary>Falsch: Zu keiner Adresse gibt es ein Programm.</summary>
    public bool HatProgramm { get; set; } = true;

    public Task Kopiere(string text)
    {
        if (Defekt)
        {
            return Task.FromException(new InvalidOperationException("Testfehler"));
        }

        Kopiert = text;
        return Task.CompletedTask;
    }

    public Task<string?> WaehleOrdner(string titel) =>
        Wirft is null ? Task.FromResult(Ordner) : Task.FromException<string?>(Wirft);

    public Task<string?> WaehleSicherung() => Task.FromResult(Sicherung);
}
