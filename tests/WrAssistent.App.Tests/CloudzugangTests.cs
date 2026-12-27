using System.Net;
using System.Text.Json;
using WrAssistent.Cloud;

namespace WrAssistent.App.Tests;

// Nie das echte Netz. Die Antworten folgen den Beispielen in den Dokumentationen, siehe docs/plan-cloud.md.
public sealed class CloudzugangTests
{
    private const string DeyeBasis = "https://eu1-developer.deyecloud.com/";
    private const string SolarmanBasis = "https://globalapi.solarmanpv.com/";
    private static CancellationToken Ende => TestContext.Current.CancellationToken;

    private const string Ja = """{"success":true}""";

    private static readonly Cloudanmeldung Anmeldung = new("app 1", "geheim", "ich@example.com", "Passwort");
    private static readonly Cloudsitzung Sitzung = new("abc", DateTimeOffset.MaxValue, new Cloudfirma(963, "Firma"), 7);

    private readonly Testnetz _netz = new();
    private readonly Sprunguhr _uhr = new();

    private Cloudzugang Baue(Cloudanbieter anbieter) => new(anbieter, _netz, _uhr);

    private static string Token(string feld, string dauer, string token = "abc") =>
        $$"""{"code":"1000000","msg":"success","success":true,"{{feld}}":"{{token}}","{{dauer}}":"5183999","uid":7}""";

    [Fact]
    public async Task Deye_meldet_sich_zuerst_ohne_und_dann_mit_der_Firma_an()
    {
        _netz.Antworten = [Token("accessToken", "expiresIn"),
            """{"success":true,"orgInfoList":[{"companyId":963,"companyName":"Muster Solar","roleName":"Administrator"}]}""",
            Token("accessToken", "expiresIn", "Bearer xyz")];

        var antwort = await Baue(Cloudanbieter.Deye).MeldeAn(Anmeldung, null, Ende);

        Assert.Equal(new Cloudsitzung("xyz", _uhr.GetUtcNow().AddSeconds(5183999), new Cloudfirma(963, "Muster Solar"), 7),
            antwort.Sitzung);
        Assert.Equal([DeyeBasis + "v1.0/account/token?appId=app%201", DeyeBasis + "v1.0/account/info",
            DeyeBasis + "v1.0/account/token?appId=app%201"], _netz.Anfragen.Select(a => a.Adresse));
        Assert.Equal([null, "bearer abc", null], _netz.Anfragen.Select(a => a.Anmeldung));
        // SHA-256 von «Passwort». Das Passwort selbst geht nie hinüber.
        var rumpf = JsonDocument.Parse(_netz.Anfragen[2].Rumpf).RootElement;
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("Passwort"u8)),
            rumpf.GetProperty("password").GetString());
        Assert.Equal("ich@example.com", rumpf.GetProperty("email").GetString());
        Assert.Equal(963, rumpf.GetProperty("companyId").GetInt64());
        Assert.DoesNotContain(_netz.Anfragen, a => a.Rumpf.Contains("\"Passwort\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Solarman_nennt_die_Firma_orgId_und_nimmt_auch_einen_Benutzernamen()
    {
        _netz.Antworten = [Token("access_token", "expires_in")];

        var antwort = await Baue(Cloudanbieter.Solarman)
            .MeldeAn(Anmeldung with { Benutzer = "vater" }, new Cloudfirma(12, "Muster"), Ende);

        Assert.Equal("abc", antwort.Sitzung!.Token);
        var anfrage = Assert.Single(_netz.Anfragen);
        Assert.Equal(SolarmanBasis + "account/v1.0/token?appId=app%201", anfrage.Adresse);
        var rumpf = JsonDocument.Parse(anfrage.Rumpf).RootElement;
        Assert.Equal(12, rumpf.GetProperty("orgId").GetInt64());
        Assert.Equal("vater", rumpf.GetProperty("username").GetString());
        Assert.False(rumpf.TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Mehrere_Firmen_kommen_zur_Auswahl_zurueck()
    {
        _netz.Antworten = [Token("accessToken", "expiresIn"),
            """{"success":true,"orgInfoList":[{"companyId":1,"companyName":"Eins"},{"companyId":2,"companyName":null}]}"""];

        var antwort = await Baue(Cloudanbieter.Deye).MeldeAn(Anmeldung, null, Ende);

        Assert.Null(antwort.Sitzung);
        Assert.Equal([new Cloudfirma(1, "Eins"), new Cloudfirma(2, "Firma 2")], antwort.Firmen);
    }

    [Fact]
    public async Task Ohne_Firma_gilt_das_private_Konto()
    {
        _netz.Antworten = [Token("accessToken", "expiresIn"), """{"success":true,"orgInfoList":null}"""];
        var antwort = await Baue(Cloudanbieter.Deye).MeldeAn(Anmeldung, null, Ende);
        Assert.Null(antwort.Sitzung!.Firma);
    }

    [Fact]
    public async Task Anlagen_von_Deye_mit_allen_und_mit_fehlenden_Feldern()
    {
        _netz.Antworten = ["""
            {"success":true,"total":3,"stationList":[
              {"id":10,"name":"Haus\nBeispiel","locationAddress":"Musterweg 1","batterySOC":56.0,"connectionStatus":"NORMAL",
               "generationPower":678.0,"lastUpdateTime":1711108284,"contactPhone":"000 000 00 01","ownerName":"Familie Beispiel"},
              {"id":11,"name":null,"ownerName":null,"batterySOC":-1,"connectionStatus":"NEU"},
              {"name":"ohne Nummer"}]}
            """];

        var anlagen = await Baue(Cloudanbieter.Deye).Anlagen(Sitzung, Ende);

        Assert.Equal(
        [
            new Cloudanlage(10, "Haus Beispiel", "Familie Beispiel", "000 000 00 01", "Musterweg 1", 678, 56,
                Cloudzustand.Verbunden, DateTimeOffset.FromUnixTimeSeconds(1711108284)),
            new Cloudanlage(11, "Anlage 11", "", "", "", null, null, Cloudzustand.Unbekannt, null),
        ], anlagen);
        Assert.Equal("""{"page":1,"size":200}""", Assert.Single(_netz.Anfragen).Rumpf);
    }

    [Fact]
    public async Task Anlagen_von_Solarman_mit_seinen_Feldnamen()
    {
        _netz.Antworten = ["""
            {"code":null,"success":true,"total":1,"stationList":[{"id":895,"name":"Hof","batterySoc":56.0,
              "networkStatus":"ALL_OFFLINE","generationPower":0.0,"lastUpdateTime":1580621692.000000000}]}
            """];

        var anlage = Assert.Single(await Baue(Cloudanbieter.Solarman).Anlagen(Sitzung, Ende));

        Assert.Equal((56.0, Cloudzustand.Offline, DateTimeOffset.FromUnixTimeSeconds(1580621692)),
            (anlage.Ladestand, anlage.Zustand, anlage.Stand));
        var anfrage = Assert.Single(_netz.Anfragen);
        Assert.Equal(SolarmanBasis + "station/v1.0/list", anfrage.Adresse);
        Assert.Equal("""{"userId":7,"companyId":963,"page":1,"size":50}""", anfrage.Rumpf);
        Assert.Equal("bearer abc", anfrage.Anmeldung);
    }

    [Fact]
    public async Task Alle_Seiten_werden_geholt_auch_wenn_die_Cloud_kleinere_liefert()
    {
        _netz.Antworten = [Seite(3, 1, 2), Seite(3, 2, 3)];
        var anlagen = await Baue(Cloudanbieter.Deye).Anlagen(Sitzung, Ende);
        Assert.Equal([1L, 2L, 3L], anlagen.Select(a => a.Id));
        Assert.Contains("\"page\":2", _netz.Anfragen[1].Rumpf);

        static string Seite(int gesamt, params int[] ids) =>
            $$"""{"success":true,"total":{{gesamt}},"stationList":[{{string.Join(",", ids.Select(i => $$"""{"id":{{i}}}"""))}}]}""";
    }

    [Fact]
    public async Task Eine_leere_Liste_ist_kein_Fehler()
    {
        _netz.Antworten = ["""{"success":true,"total":0,"stationList":null}"""];
        Assert.Empty(await Baue(Cloudanbieter.Solarman).Anlagen(Sitzung, Ende));
    }

    [Theory]
    [InlineData(Cloudanbieter.Deye, DeyeBasis + "v1.0/station/device", """{"stationIds":[10],"page":1,"size":200}""")]
    [InlineData(Cloudanbieter.Solarman, SolarmanBasis + "station/v1.0/device",
        """{"userId":7,"companyId":963,"stationId":10,"page":1,"size":200}""")]
    public async Task Nur_Wechselrichter_zaehlen_nicht_der_Logger(Cloudanbieter anbieter, string adresse, string rumpf)
    {
        _netz.Antworten = ["""
            {"success":true,"total":3,"deviceListItems":[{"deviceSn":"2212228299","deviceType":"INVERTER"},
              {"deviceSn":"2775784642","deviceType":"COLLECTOR"},{"deviceSn":"","deviceType":"INVERTER"}]}
            """];

        Assert.Equal(["2212228299"], await Baue(anbieter).Wechselrichter(Sitzung, 10, Ende));
        var anfrage = Assert.Single(_netz.Anfragen);
        Assert.Equal((adresse, rumpf), (anfrage.Adresse, anfrage.Rumpf));
    }

    // Beide Schnittstellen könnten auch steuern, anlegen und löschen.
    [Theory]
    [InlineData(Cloudanbieter.Deye)]
    [InlineData(Cloudanbieter.Solarman)]
    public async Task Es_werden_nur_die_vier_Adressen_zum_Lesen_aufgerufen(Cloudanbieter anbieter)
    {
        _netz.Immer = """
            {"success":true,"accessToken":"abc","access_token":"abc","orgInfoList":[{"companyId":1,"companyName":"Eins"}]}
            """;
        var zugang = Baue(anbieter);
        await zugang.MeldeAn(Anmeldung, null, Ende);
        await zugang.Anlagen(Sitzung, Ende);
        await zugang.Wechselrichter(Sitzung, 10, Ende);

        var basis = anbieter == Cloudanbieter.Deye ? DeyeBasis + "v1.0/" : SolarmanBasis;
        string[] erlaubt = anbieter == Cloudanbieter.Deye
            ? ["account/token", "account/info", "station/list", "station/device"]
            : ["account/v1.0/token", "account/v1.0/info", "station/v1.0/list", "station/v1.0/device"];
        Assert.Equal(erlaubt.Select(p => basis + p).Order(),
            _netz.Anfragen.Select(a => a.Adresse.Split('?')[0]).Distinct().Order());
        // Andere Aufrufe hat der Zugang nicht: Jede öffentliche Methode ist oben dabei.
        Assert.Equal(["Anlagen", "MeldeAn", "Wechselrichter"], typeof(Cloudzugang)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name).Order());
    }

    [Theory]
    [InlineData(200, """{"success":false,"code":"2101019","msg":"auth invalid token"}""", true, "gilt nicht mehr")]
    [InlineData(401, "", true, "gilt nicht mehr")]
    [InlineData(200, """{"success":false,"code":"2101010","msg":"x"}""", false, "Kontingent")]
    [InlineData(200, """{"success":false,"code":"2101002","msg":"x"}""", false, "Zu viele")]
    [InlineData(429, "", false, "Zu viele")]
    [InlineData(200, """{"success":false,"code":"42","msg":"etwas anderes"}""", false, "«etwas anderes», Nummer 42")]
    [InlineData(503, "<html>", false, "Fehler 503")]
    [InlineData(302, "", false, "Fehler 302")]
    [InlineData(200, "[]", false, "ohne Begründung")]
    [InlineData(200, "{}", false, "ohne Begründung")]
    public async Task Fehler_der_Cloud_werden_verstaendlich(int code, string text, bool neuAnmelden, string erwartet)
    {
        (_netz.Code, _netz.Immer) = ((HttpStatusCode)code, text);
        var fehler = await Assert.ThrowsAsync<CloudFehler>(() => Baue(Cloudanbieter.Solarman).Anlagen(Sitzung, Ende));
        Assert.Contains(erwartet, fehler.Message);
        Assert.Equal(neuAnmelden, fehler.NeuAnmelden);
    }

    [Fact]
    public async Task Ein_falsches_Passwort_nennt_die_vier_Felder()
    {
        _netz.Immer = """{"success":false,"code":"2101025","msg":"AUTH_INVALID_USERNAME_OR_PASSWORD"}""";
        var fehler = await Assert.ThrowsAsync<CloudFehler>(() => Baue(Cloudanbieter.Deye).MeldeAn(Anmeldung, null, Ende));
        Assert.Contains("AppId, AppSecret, Benutzer und Passwort", fehler.Message);
    }

    [Fact]
    public async Task Ohne_Token_gibt_es_keine_Sitzung()
    {
        _netz.Immer = Ja;
        await Assert.ThrowsAsync<CloudFehler>(() => Baue(Cloudanbieter.Deye).MeldeAn(Anmeldung, null, Ende));
    }

    [Fact]
    public async Task Ohne_Internet_steht_das_da_und_ein_Abbruch_ist_kein_Fehler()
    {
        _netz.Ausnahme = new HttpRequestException("weg");
        var fehler = await Assert.ThrowsAsync<CloudFehler>(() => Baue(Cloudanbieter.Deye).Anlagen(Sitzung, Ende));
        Assert.StartsWith("Keine Verbindung zu Deye Cloud", fehler.Message);

        _netz.Ausnahme = new TaskCanceledException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Baue(Cloudanbieter.Deye).Anlagen(Sitzung, new CancellationToken(true)));
    }

    [Fact]
    public async Task Bei_Solarman_wartet_die_App_nach_45_Aufrufen_bis_die_Minute_um_ist()
    {
        _netz.Immer = Ja;
        var beginn = _uhr.GetUtcNow();
        var solarman = Baue(Cloudanbieter.Solarman);
        for (var i = 0; i < 45; i++)
        {
            await solarman.Wechselrichter(Sitzung, i, Ende);
        }

        Assert.Equal(beginn, _uhr.GetUtcNow());
        await solarman.Wechselrichter(Sitzung, 45, Ende);
        Assert.Equal(beginn.AddMinutes(1), _uhr.GetUtcNow());
    }

    [Fact]
    public void Geheimnisse_stehen_in_keinem_Text()
    {
        Assert.DoesNotContain("geheim", Anmeldung.ToString());
        Assert.DoesNotContain("abc", Sitzung.ToString());
        Assert.DoesNotContain("geheim", new Cloudkontodaten("app", "geheim", "ich", Sitzung).ToString());
    }

    private sealed record Anfrage(string Adresse, string Rumpf, string? Anmeldung);

    private sealed class Testnetz : HttpMessageHandler
    {
        private int _naechste;

        public string[] Antworten { get; set; } = [];

        public string? Immer { get; set; }

        public HttpStatusCode Code { get; set; } = HttpStatusCode.OK;

        public Exception? Ausnahme { get; set; }

        public List<Anfrage> Anfragen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage anfrage, CancellationToken ende)
        {
            Assert.Equal(HttpMethod.Post, anfrage.Method);
            Anfragen.Add(new Anfrage(anfrage.RequestUri!.AbsoluteUri, await anfrage.Content!.ReadAsStringAsync(ende),
                anfrage.Headers.Authorization?.ToString()));
            return Ausnahme is { } e ? throw e
                : new HttpResponseMessage(Code) { Content = new StringContent(Immer ?? Antworten[_naechste++]) };
        }
    }

    // Wer wartet, dem springt die Zeit gleich vor.
    private sealed class Sprunguhr : TimeProvider
    {
        private DateTimeOffset _jetzt = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _jetzt;

        public override ITimer CreateTimer(TimerCallback ruf, object? zustand, TimeSpan faellig, TimeSpan periode)
        {
            _jetzt += faellig;
            return TimeProvider.System.CreateTimer(ruf, zustand, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }
}
