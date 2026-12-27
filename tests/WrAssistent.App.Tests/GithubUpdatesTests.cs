using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WrAssistent.Update;

namespace WrAssistent.App.Tests;

// Nie das echte Netz: Jede Antwort ist nachgestellt, und statt eines Setups startet nichts.
public sealed class GithubUpdatesTests : IDisposable
{
    private const string Setup = "https://github.com/guykru/Wechselrichter-Assistent/releases/download/v1.3.0/Wechselrichter-Assistent-Setup.exe";
    private static readonly byte[] Inhalt = Encoding.ASCII.GetBytes(new string('x', 200_000));

    private readonly string _ordner = Path.Combine(Directory.CreateTempSubdirectory("wr-update-").FullName, "neu");
    private readonly Testnetz _netz = new();
    private readonly List<string> _gestartet = [];

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_ordner)!, recursive: true);

    private GithubUpdates Baue(string installiert = "1.2.0", string datei = Updateweg.Setup) =>
        new(Version.Parse(installiert), _netz, _ordner, new Updateweg(datei, true, pfad =>
        {
            _gestartet.Add(pfad);
            return Task.CompletedTask;
        }, "Abgelehnt"));

    private static string Antwort(string tag = "v1.3.0", string name = "Wechselrichter-Assistent-Setup.exe",
        string adresse = Setup, string? digest = null, long? bytes = null, bool entwurf = false, bool vorab = false) =>
        JsonSerializer.Serialize(new
        {
            tag_name = tag,
            draft = entwurf,
            prerelease = vorab,
            assets = new[]
            {
                new
                {
                    name,
                    size = bytes ?? Inhalt.Length,
                    digest = digest ?? "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Inhalt)),
                    browser_download_url = adresse,
                },
            },
        });

    private async Task<Updateangebot> Finde(string? antwort = null)
    {
        _netz.Text = antwort ?? Antwort();
        return (await Baue().Suche(CancellationToken.None))!;
    }

    [Theory]
    [InlineData("1.2.0", true)]
    [InlineData("1.2.9.0", true)]
    [InlineData("1.3.0", false)]
    [InlineData("1.3.0.0", false)]
    [InlineData("1.10.0", false)]
    [InlineData("2.0.0", false)]
    public async Task Nur_eine_neuere_Version_ist_ein_Angebot(string installiert, bool erwartet)
    {
        _netz.Text = Antwort();
        var angebot = await Baue(installiert).Suche(CancellationToken.None);
        Assert.Equal(erwartet ? new Version(1, 3, 0) : null, angebot?.Version);
    }

    [Fact]
    public async Task Die_Anfrage_geht_fest_an_das_Repository_und_verraet_nichts()
    {
        await Finde();
        var anfrage = Assert.Single(_netz.Anfragen);
        Assert.Equal("https://api.github.com/repositories/1512679736/releases/latest", anfrage.Adresse);
        Assert.Equal(HttpMethod.Get, anfrage.Art);
        // GitHub verlangt einen Namen. Die installierte Version steht nicht dabei.
        Assert.Equal("Wechselrichter-Assistent", anfrage.Kopf["User-Agent"]);
        Assert.Equal(["Accept", "User-Agent"], anfrage.Kopf.Keys.Order());
    }

    public static TheoryData<string> Unbrauchbar => new(
        "",
        "<html>",
        "[]",
        "{}",
        """{"tag_name":7,"assets":{}}""",
        Antwort(tag: "neu"),
        Antwort(tag: "v1.3"),
        Antwort(entwurf: true),
        Antwort(vorab: true),
        Antwort(digest: ""),
        Antwort(digest: "sha256:123"),
        Antwort(digest: "md5:0123456789abcdef0123456789abcdef"),
        Antwort(bytes: 0),
        Antwort(bytes: 2_000_000_000),
        Antwort(adresse: Setup.Replace("https:", "http:")),
        Antwort(adresse: Setup.Replace("github.com", "github.com.example.org")),
        Antwort(adresse: "kein Link"));

    [Theory]
    [MemberData(nameof(Unbrauchbar))]
    public async Task Eine_unbrauchbare_Antwort_ist_ein_Fehler_und_kein_Angebot(string antwort)
    {
        _netz.Text = antwort;
        await Assert.ThrowsAsync<UpdateFehler>(() => Baue().Suche(CancellationToken.None));
    }

    [Theory]
    [InlineData("Wechselrichter-Assistent-Schreibtest-Setup.exe")]
    [InlineData(Updateweg.Dmg)]
    public async Task Fehlt_die_Datei_fuer_dieses_System_sagt_die_App_das(string name)
    {
        _netz.Text = Antwort(name: name);
        var fehler = await Assert.ThrowsAsync<UpdateFehler>(() => Baue().Suche(CancellationToken.None));
        Assert.Contains("1.3.0", fehler.Message);
        Assert.Contains("noch nicht für dieses System", fehler.Message);
        Assert.Null(await Baue("1.3.0").Suche(CancellationToken.None));
    }

    [Fact]
    public async Task Der_Mac_nimmt_aus_demselben_Release_das_DMG()
    {
        _netz.Text = Antwort().Replace("\"assets\":[", "\"assets\":["
            + JsonSerializer.Serialize(new
            {
                name = Updateweg.Dmg,
                size = 7,
                digest = "sha256:" + new string('a', 64),
                browser_download_url = Setup.Replace("Setup.exe", "Mac.dmg"),
            }) + ",");

        var mac = await Baue(datei: Updateweg.Dmg).Suche(CancellationToken.None);
        var windows = await Baue().Suche(CancellationToken.None);

        Assert.EndsWith("/Wechselrichter-Assistent-Mac.dmg", mac!.Adresse.ToString());
        Assert.Equal((7, new string('a', 64)), (mac.Bytes, mac.Sha256));
        Assert.EndsWith("/Wechselrichter-Assistent-Setup.exe", windows!.Adresse.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Ein_Fehler_von_GitHub_wird_genannt(HttpStatusCode code)
    {
        _netz.Code = code;
        var fehler = await Assert.ThrowsAsync<UpdateFehler>(() => Baue().Suche(CancellationToken.None));
        Assert.Contains(((int)code).ToString(), fehler.Message);
    }

    [Fact]
    public async Task Ohne_Internet_sagt_die_App_das()
    {
        _netz.Ausnahme = new HttpRequestException("No such host");
        var fehler = await Assert.ThrowsAsync<UpdateFehler>(() => Baue().Suche(CancellationToken.None));
        Assert.Contains("Internet", fehler.Message);
    }

    [Fact]
    public async Task Ein_geprueftes_Setup_liegt_bereit_und_startet_erst_auf_Verlangen()
    {
        var angebot = await Finde();
        _netz.Daten = Inhalt;
        var anteile = new List<double>();

        using var datei = await Baue().Lade(angebot, new Sofort(anteile.Add), CancellationToken.None);

        Assert.Equal(Setup, _netz.Anfragen[^1].Adresse);
        Assert.Equal(Inhalt, await LiesGesperrt(datei.Pfad));
        Assert.Equal(1, anteile[^1]);
        Assert.Equal(anteile.Order(), anteile);
        Assert.Empty(_gestartet);

        await Baue().Starte(datei);
        Assert.Equal([datei.Pfad], _gestartet);
    }

    [Fact]
    public async Task Bis_zum_Start_kann_niemand_die_Datei_aendern()
    {
        // Unter Linux sperrt .NET nur gegen Programme, die selbst auch sperren.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var angebot = await Finde();
        _netz.Daten = Inhalt;
        using var datei = await Baue().Lade(angebot, new Sofort(_ => { }), CancellationToken.None);
        Assert.Throws<IOException>(() => File.Open(datei.Pfad, FileMode.Open, FileAccess.Write, FileShare.ReadWrite));
    }

    public static TheoryData<string> Falsch => ["anders", "kurz", "lang", "leer"];

    [Theory]
    [MemberData(nameof(Falsch))]
    public async Task Stimmt_die_Datei_nicht_wird_sie_geloescht(string wie)
    {
        var angebot = await Finde();
        _netz.Daten = wie switch
        {
            "anders" => [.. Inhalt[..^1], (byte)'y'],
            "kurz" => Inhalt[..^1],
            "lang" => [.. Inhalt, (byte)'x'],
            _ => [],
        };

        await Assert.ThrowsAsync<UpdateFehler>(() => Baue().Lade(angebot, new Sofort(_ => { }), CancellationToken.None));

        Assert.False(Directory.Exists(_ordner) && Directory.EnumerateFileSystemEntries(_ordner).Any());
        Assert.Empty(_gestartet);
    }

    [Fact]
    public async Task Ein_Abbruch_laesst_nichts_zurueck()
    {
        var angebot = await Finde();
        _netz.Daten = Inhalt;
        using var ende = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Baue().Lade(angebot, new Sofort(_ => ende.Cancel()), ende.Token));

        Assert.False(Directory.Exists(_ordner) && Directory.EnumerateFileSystemEntries(_ordner).Any());
    }

    [Fact]
    public async Task Reste_eines_frueheren_Updates_verschwinden()
    {
        Directory.CreateDirectory(_ordner);
        File.WriteAllText(Path.Combine(_ordner, "alt.exe"), "alt");
        var angebot = await Finde();
        _netz.Daten = Inhalt;
        using var datei = await Baue().Lade(angebot, new Sofort(_ => { }), CancellationToken.None);
        Assert.Equal([datei.Pfad], Directory.GetFiles(_ordner));
    }

    [Fact]
    public async Task Laesst_sich_das_Setup_nicht_starten_wird_das_gemeldet()
    {
        var angebot = await Finde();
        _netz.Daten = Inhalt;
        var updates = new GithubUpdates(new Version(1, 2, 0), _netz, _ordner,
            new Updateweg(Updateweg.Setup, true, _ => throw new System.ComponentModel.Win32Exception(4551), "Abgelehnt"));
        using var datei = await updates.Lade(angebot, new Sofort(_ => { }), CancellationToken.None);
        var fehler = await Assert.ThrowsAsync<UpdateFehler>(() => updates.Starte(datei));
        Assert.StartsWith("Abgelehnt: ", fehler.Message);
    }

    private static async Task<byte[]> LiesGesperrt(string pfad)
    {
        await using var strom = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ziel = new MemoryStream();
        await strom.CopyToAsync(ziel);
        return ziel.ToArray();
    }

    // Progress<T> meldet erst später und in einem anderen Faden.
    private sealed class Sofort(Action<double> melde) : IProgress<double>
    {
        public void Report(double value) => melde(value);
    }

    private sealed record Anfrage(HttpMethod Art, string Adresse, Dictionary<string, string> Kopf);

    private sealed class Testnetz : HttpMessageHandler
    {
        public string Text { get; set; } = "";

        public byte[]? Daten { get; set; }

        public HttpStatusCode Code { get; set; } = HttpStatusCode.OK;

        public Exception? Ausnahme { get; set; }

        public List<Anfrage> Anfragen { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken ende)
        {
            Anfragen.Add(new Anfrage(anfrage.Method, anfrage.RequestUri!.ToString(),
                anfrage.Headers.ToDictionary(k => k.Key, k => string.Join(" ", k.Value))));
            return Ausnahme is { } e ? Task.FromException<HttpResponseMessage>(e)
                : Task.FromResult(new HttpResponseMessage(Code)
                {
                    Content = Daten is { } d ? new StreamContent(new MemoryStream(d)) : new StringContent(Text),
                });
        }
    }
}
