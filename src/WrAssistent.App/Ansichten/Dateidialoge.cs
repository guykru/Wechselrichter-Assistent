using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Ansichten;

/// <summary>Die Auswahlfenster des Betriebssystems.</summary>
public sealed class Dateidialoge(TopLevel fenster) : IDateidialoge
{
    public Task<string?> SpeicherePdf(string titel, string dateiname) =>
        Speichere(titel, dateiname, "pdf", new FilePickerFileType("PDF") { Patterns = ["*.pdf"] });

    public Task<string?> SpeichereText(string titel, string dateiname) =>
        Speichere(titel, dateiname, "txt", FilePickerFileTypes.TextPlain);

    public async Task<IReadOnlyList<string>> WaehleFotos() => Pfade(await fenster.StorageProvider
        .OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Fotos auswählen",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Fotos (JPEG, PNG)") { Patterns = ["*.jpg", "*.jpeg", "*.png"] }],
        }));

    public Task<bool> Oeffne(string pfad) => fenster.Launcher.LaunchFileInfoAsync(new FileInfo(pfad));

    public Task<bool> OeffneAdresse(Uri adresse) => fenster.Launcher.LaunchUriAsync(adresse);

    public Task Kopiere(string text) => fenster.Clipboard is { } ablage ? ablage.SetTextAsync(text)
        : throw new InvalidOperationException("Es gibt keine Zwischenablage.");

    public static IReadOnlyList<string> Pfade(IEnumerable<IStorageItem> dateien) =>
        [.. dateien.Select(d => d.TryGetLocalPath()).OfType<string>()];

    private async Task<string?> Speichere(string titel, string dateiname, string endung, FilePickerFileType art)
    {
        var datei = await fenster.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = titel,
            SuggestedFileName = dateiname,
            DefaultExtension = endung,
            FileTypeChoices = [art],
            ShowOverwritePrompt = true,
        });
        return Pfad(datei);
    }

    public async Task<string?> WaehleOrdner(string titel) => Pfad((await fenster.StorageProvider
        .OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = titel })).FirstOrDefault());

    public async Task<string?> WaehleSicherung() => Pfad((await fenster.StorageProvider
        .OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Sicherung wählen",
            FileTypeFilter = [new FilePickerFileType("Sicherung") { Patterns = ["*.wrsicherung"] }],
        })).FirstOrDefault());

    public async Task<string?> WaehleLogo() => Pfad((await fenster.StorageProvider
        .OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Logo wählen",
            FileTypeFilter = [new FilePickerFileType("Bild (PNG, JPEG)") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        })).FirstOrDefault());

    // Ein Handy am USB-Kabel hat keinen Pfad. Abgebrochen wäre dafür die falsche Antwort.
    private static string? Pfad(IStorageItem? element) => element is null ? null
        : element.TryGetLocalPath() ?? throw new IOException("Dieser Ort lässt sich nicht verwenden. Wähle einen normalen Ordner.");
}
