using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace WrAssistent.Update;

/// <summary>Eine neuere Version, die sich installieren lässt.</summary>
/// <param name="Sha256">Prüfsumme der Datei laut GitHub, 64 Zeichen.</param>
public sealed record Updateangebot(Version Version, Uri Adresse, string Sha256, long Bytes);

/// <summary>Suchen, Laden oder Starten ging nicht. Die Meldung ist für den Installateur.</summary>
public sealed class UpdateFehler(string meldung, Exception? grund = null) : Exception(meldung, grund);

/// <summary>Ein geladenes und geprüftes Setup oder DMG. Bis zum Freigeben kann niemand die Datei ändern.</summary>
public sealed class Updatedatei(string pfad, IDisposable sperre) : IDisposable
{
    public string Pfad { get; } = pfad;

    public void Dispose() => sperre.Dispose();
}

public interface IUpdates
{
    /// <summary>Ob sich die App hier selbst ersetzen kann. Sonst nennt sie die neue Version bloss.</summary>
    bool KannInstallieren { get; }

    /// <summary>Null, wenn die installierte Version die neuste ist.</summary>
    Task<Updateangebot?> Suche(CancellationToken ende);

    /// <param name="fortschritt">Von 0 bis 1.</param>
    Task<Updatedatei> Lade(Updateangebot angebot, IProgress<double> fortschritt, CancellationToken ende);

    /// <summary>Beginnt das Ersetzen. Danach muss die App schliessen, die neue öffnet sich von selbst.</summary>
    Task Starte(Updatedatei datei);
}

/// <summary>Was sich je nach System unterscheidet.</summary>
/// <param name="Datei">So heisst die Datei im Release. Nie ändern, sonst finden installierte Apps kein Update mehr.</param>
/// <param name="Starte">Bekommt den Pfad der geprüften Datei.</param>
/// <param name="Ablehnung">Anfang der Meldung, wenn das Starten scheitert.</param>
internal sealed record Updateweg(string Datei, bool KannInstallieren, Func<string, Task> Starte, string Ablehnung)
{
    public const string Setup = "Wechselrichter-Assistent-Setup.exe";
    public const string Dmg = "Wechselrichter-Assistent-Mac.dmg";

    public static Updateweg Hier()
    {
        if (OperatingSystem.IsMacOS())
        {
            var app = Mactausch.App(AppContext.BaseDirectory);
            return new Updateweg(Dmg, app is not null, dmg => Mactausch.Starte(dmg, app!, Environment.ProcessId),
                "Die neue Version liess sich nicht installieren, die bisherige bleibt");
        }

        return new Updateweg(Setup, OperatingSystem.IsWindows(), StarteSetup, "Windows hat das Setup nicht gestartet");
    }

    // Ohne den Umweg über den Explorer: So weiss die App sicher, ob das Setup läuft.
    private static Task StarteSetup(string pfad)
    {
        // Mit /SILENT zeigt es nur den Fortschritt und allfällige Fehler. /NEUSTART kennt nur installer/setup.iss.
        using var lauf = Process.Start(new ProcessStartInfo(pfad, ["/SILENT", "/NORESTART", "/NEUSTART=ja"])
        {
            UseShellExecute = false,
        });
        return Task.CompletedTask;
    }
}

/// <summary>
/// Holt neue Versionen von GitHub. Der einzige Ort, an dem die App ins Internet geht, und nur auf Knopfdruck.
/// Warum welche Prüfung nötig ist, steht in docs/plan-update.md.
/// </summary>
public sealed class GithubUpdates : IUpdates
{
    // Die Nummer gehört für immer zu guykru/Wechselrichter-Assistent. Ein Name könnte später jemand anderem gehören.
    private const string Neuste = "https://api.github.com/repositories/1512679736/releases/latest";
    private const string Pruefsumme = "sha256:";
    private const long Hoechstgroesse = 500_000_000;
    private static readonly TimeSpan Suchzeit = TimeSpan.FromSeconds(20);

    // So lange darf die Leitung stocken. Ein langsamer Download an sich ist kein Fehler.
    private static readonly TimeSpan Stillstand = TimeSpan.FromSeconds(60);

    private readonly HttpClient _netz;
    private readonly Version _installiert;
    private readonly string _ordner;
    private readonly Updateweg _weg;

    /// <param name="installiert">Nur eine neuere Version ist ein Angebot.</param>
    public GithubUpdates(Version installiert)
        : this(installiert, new HttpClientHandler(),
            Path.Combine(Path.GetTempPath(), "Wechselrichter-Assistent-Update"), Updateweg.Hier())
    {
    }

    /// <summary>Für Tests, ohne echtes Netz und ohne echtes Setup.</summary>
    internal GithubUpdates(Version installiert, HttpMessageHandler netz, string ordner, Updateweg weg)
    {
        _netz = Baue(netz);
        _installiert = Dreistellig(installiert);
        _ordner = ordner;
        _weg = weg;
    }

    public bool KannInstallieren => _weg.KannInstallieren;

    public async Task<Updateangebot?> Suche(CancellationToken ende)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ende);
        frist.CancelAfter(Suchzeit);
        string text;
        try
        {
            using var antwort = await _netz.GetAsync(Neuste, frist.Token);
            PruefeCode(antwort);
            text = await antwort.Content.ReadAsStringAsync(frist.Token);
        }
        catch (Exception e) when (IstNetzfehler(e, ende))
        {
            throw KeineVerbindung(e);
        }

        var (version, angebot) = Lies(text, _weg.Datei)
            ?? throw new UpdateFehler("Die Antwort von GitHub ist unbrauchbar. Versuche es später nochmals.");
        if (version <= _installiert)
        {
            return null;
        }

        // Das DMG kann später dazukommen als das Setup.
        return angebot ?? throw new UpdateFehler(
            $"Version {version} gibt es, aber noch nicht für dieses System. Versuche es später nochmals.");
    }

    public async Task<Updatedatei> Lade(Updateangebot angebot, IProgress<double> fortschritt, CancellationToken ende)
    {
        var fertig = false;
        FileStream? sperre = null;
        try
        {
            Raeume();
            Directory.CreateDirectory(_ordner);
            var pfad = Path.Combine(_ordner, _weg.Datei);
            await LadeNach(pfad, angebot, fortschritt, ende);

            // Erst sperren, dann prüfen: Geprüft ist so genau das, was nachher startet.
            sperre = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (sperre.Length != angebot.Bytes
                || Convert.ToHexStringLower(await SHA256.HashDataAsync(sperre, ende)) != angebot.Sha256)
            {
                throw Beschaedigt();
            }

            fertig = true;
            return new Updatedatei(pfad, sperre);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UpdateFehler($"Das Update liess sich nicht speichern: {e.Message}", e);
        }
        finally
        {
            if (!fertig)
            {
                sperre?.Dispose();
                Raeume();
            }
        }
    }

    public async Task Starte(Updatedatei datei)
    {
        try
        {
            await _weg.Starte(datei.Pfad);
        }
        // Etwa wenn eine Richtlinie oder ein Virenschutz unsignierte Programme verbietet.
        catch (Exception e)
        {
            throw new UpdateFehler($"{_weg.Ablehnung}: {e.Message}", e);
        }
    }

    private async Task LadeNach(string pfad, Updateangebot angebot, IProgress<double> fortschritt, CancellationToken ende)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ende);
        frist.CancelAfter(Stillstand);
        await using var ziel = new FileStream(pfad, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using var antwort = await _netz.GetAsync(angebot.Adresse, HttpCompletionOption.ResponseHeadersRead, frist.Token);
            PruefeCode(antwort);
            await using var quelle = await antwort.Content.ReadAsStreamAsync(frist.Token);
            var puffer = new byte[81920];
            long geladen = 0;
            while (await LiesTeil(quelle, puffer, frist.Token) is var n and > 0)
            {
                geladen += n;
                // Mehr als angekündigt: nicht weiterladen, sonst füllt es die Festplatte.
                if (geladen > angebot.Bytes)
                {
                    throw Beschaedigt();
                }

                await ziel.WriteAsync(puffer.AsMemory(0, n), ende);
                fortschritt.Report((double)geladen / angebot.Bytes);
                frist.CancelAfter(Stillstand);
            }
        }
        catch (Exception e) when (IstNetzfehler(e, ende))
        {
            throw KeineVerbindung(e);
        }
    }

    // Eine abgerissene Leitung ist eine IOException. Sie soll nicht nach einem Fehler der Festplatte aussehen.
    private static async Task<int> LiesTeil(Stream quelle, byte[] puffer, CancellationToken ende)
    {
        try
        {
            return await quelle.ReadAsync(puffer, ende);
        }
        catch (IOException e)
        {
            throw new HttpRequestException(e.Message, e);
        }
    }

    // Null, wenn etwas fehlt oder nicht passt. Lieber kein Update als eines von zweifelhafter Herkunft.
    // Ist nur die Datei für dieses System noch nicht da, fehlt das Angebot, die Version steht trotzdem fest.
    private static (Version Version, Updateangebot? Angebot)? Lies(string text, string name)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            var wurzel = json.RootElement;
            if (wurzel.GetProperty("draft").GetBoolean() || wurzel.GetProperty("prerelease").GetBoolean()
                || wurzel.GetProperty("tag_name").GetString() is not ['v', .. var nummer]
                || !Version.TryParse(nummer, out var version) || version.Build < 0 || version.Revision >= 0)
            {
                return null;
            }

            var dateien = wurzel.GetProperty("assets").EnumerateArray()
                .Where(a => a.GetProperty("name").GetString() == name).ToList();
            if (dateien.Count == 0)
            {
                return (version, null);
            }

            var datei = dateien.Single();
            var bytes = datei.GetProperty("size").GetInt64();
            var summe = datei.GetProperty("digest").GetString() ?? "";
            return bytes is > 0 and <= Hoechstgroesse
                && summe.StartsWith(Pruefsumme, StringComparison.Ordinal)
                && summe[Pruefsumme.Length..] is { Length: 64 } sha && sha.All(char.IsAsciiHexDigitLower)
                && Uri.TryCreate(datei.GetProperty("browser_download_url").GetString(), UriKind.Absolute, out var adresse)
                && adresse is { Scheme: "https", Host: "github.com" }
                ? (version, new Updateangebot(version, adresse, sha, bytes))
                : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    private void Raeume()
    {
        try
        {
            if (Directory.Exists(_ordner))
            {
                Directory.Delete(_ordner, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Liegt die alte Datei noch da, scheitert das Anlegen des neuen mit einer Meldung.
        }
    }

    private static HttpClient Baue(HttpMessageHandler netz)
    {
        var client = new HttpClient(netz) { Timeout = Timeout.InfiniteTimeSpan };
        // Ohne Version: GitHub soll nicht erfahren, was hier installiert ist.
        client.DefaultRequestHeaders.Add("User-Agent", "Wechselrichter-Assistent");
        client.DefaultRequestHeaders.Add("Accept", "*/*");
        return client;
    }

    private static void PruefeCode(HttpResponseMessage antwort)
    {
        if (!antwort.IsSuccessStatusCode)
        {
            throw new UpdateFehler($"GitHub antwortet mit dem Fehler {(int)antwort.StatusCode}. Versuche es später nochmals.");
        }
    }

    private static bool IstNetzfehler(Exception e, CancellationToken ende) =>
        e is HttpRequestException || (e is OperationCanceledException && !ende.IsCancellationRequested);

    private static UpdateFehler KeineVerbindung(Exception e) =>
        new("Keine Verbindung zu GitHub. Prüfe, ob der Laptop im Internet ist, und versuche es nochmals.", e);

    private static UpdateFehler Beschaedigt() =>
        new("Die geladene Datei stimmt nicht mit der Prüfsumme überein und wurde gelöscht. Es ist nichts installiert.");

    private static Version Dreistellig(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
