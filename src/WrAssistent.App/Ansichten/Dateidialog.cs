using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WrAssistent.App.Ansichten;

/// <summary>Die echten Dateifenster, über dem Fenster, in dem <paramref name="ort"/> liegt.</summary>
public sealed class Dateidialog(Visual ort) : IDateidialog
{
    private TopLevel Fenster => TopLevel.GetTopLevel(ort)
        ?? throw new InvalidOperationException("Die Ansicht ist in keinem Fenster.");

    public async Task<IReadOnlyList<string>> WaehleFotos()
    {
        var dateien = await Fenster.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Fotos auswählen",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Fotos (JPEG, PNG)") { Patterns = ["*.jpg", "*.jpeg", "*.png"] }],
        });
        return Pfade(dateien);
    }

    public async Task<string?> WaehlePdfZiel(string dateiname)
    {
        var datei = await Fenster.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Protokoll speichern",
            SuggestedFileName = dateiname,
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
        });
        return datei?.TryGetLocalPath();
    }

    public Task<bool> Oeffne(string pfad) => Fenster.Launcher.LaunchFileInfoAsync(new FileInfo(pfad));

    public static IReadOnlyList<string> Pfade(IEnumerable<IStorageItem> dateien) =>
        [.. dateien.Select(d => d.TryGetLocalPath()).OfType<string>()];
}
