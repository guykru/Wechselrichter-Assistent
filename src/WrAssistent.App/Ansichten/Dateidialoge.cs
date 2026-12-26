using Avalonia.Controls;
using Avalonia.Platform.Storage;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Ansichten;

/// <summary>Die Auswahlfenster des Betriebssystems.</summary>
public sealed class Dateidialoge(TopLevel fenster) : IDateidialoge
{
    public async Task<string?> SpeicherePdf(string titel, string dateiname)
    {
        var datei = await fenster.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = titel,
            SuggestedFileName = dateiname,
            DefaultExtension = "pdf",
            FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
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

    // Ein Handy am USB-Kabel hat keinen Pfad. Abgebrochen wäre dafür die falsche Antwort.
    private static string? Pfad(IStorageItem? element) => element is null ? null
        : element.TryGetLocalPath() ?? throw new IOException("Dieser Ort lässt sich nicht verwenden. Wähle einen normalen Ordner.");
}
