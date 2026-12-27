using System.Diagnostics;

namespace WrAssistent.Update;

/// <summary>
/// Ersetzt die App auf dem Mac durch die aus einem geprüften DMG. Ein Setup gibt es dort nicht, und solange die App
/// läuft, darf sich an ihren Dateien nichts ändern. Darum tauscht ein kleines Skript, sobald sie zu ist.
/// </summary>
internal static class Mactausch
{
    private static readonly TimeSpan Hoechstdauer = TimeSpan.FromMinutes(3);

    /// <summary>Der Ordner «….app» zum laufenden Programm. Null, wenn sie sich dort nicht ersetzen lässt.</summary>
    /// <param name="programmordner">Wo das Programm liegt, AppContext.BaseDirectory.</param>
    public static string? App(string programmordner)
    {
        const string innen = "/Contents/MacOS";
        var ordner = programmordner.TrimEnd('/');
        return ordner.EndsWith(".app" + innen, StringComparison.Ordinal)
            // Direkt aus dem DMG gestartet, oder von macOS an einen schreibgeschützten Ort gespiegelt.
            && !ordner.StartsWith("/Volumes/", StringComparison.Ordinal)
            && !ordner.Contains("/AppTranslocation/", StringComparison.Ordinal)
            ? ordner[..^innen.Length]
            : null;
    }

    /// <summary>Danach muss der Prozess enden. Tut er es nicht, bleibt die bisherige App.</summary>
    public static async Task Starte(string dmg, string app, int prozess)
    {
        await Fuehre(Skript("mac-vorbereiten.sh"), dmg, app);
        // Eine eigene Prozessgruppe, damit das Skript die App überlebt.
        await Fuehre("set -m; /bin/bash -c \"$1\" tausch \"$2\" \"$3\" &",
            Skript("mac-tauschen.sh"), app, prozess.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static async Task Fuehre(string skript, params string[] angaben)
    {
        using var lauf = Process.Start(new ProcessStartInfo("/bin/bash", ["-c", skript, "update", .. angaben])
        {
            UseShellExecute = false,
            RedirectStandardError = true,
        })!;
        using var frist = new CancellationTokenSource(Hoechstdauer);
        try
        {
            var meldung = await lauf.StandardError.ReadToEndAsync(frist.Token);
            await lauf.WaitForExitAsync(frist.Token);
            if (lauf.ExitCode != 0)
            {
                throw new IOException(meldung.Trim());
            }
        }
        catch (OperationCanceledException e)
        {
            lauf.Kill(entireProcessTree: true);
            throw new IOException("Es dauert zu lange.", e);
        }
    }

    private static string Skript(string name)
    {
        using var strom = typeof(Mactausch).Assembly.GetManifestResourceStream(name)!;
        using var leser = new StreamReader(strom);
        return leser.ReadToEnd();
    }
}
