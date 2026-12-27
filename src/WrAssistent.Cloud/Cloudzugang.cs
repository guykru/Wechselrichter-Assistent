using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WrAssistent.Cloud;

/// <summary>
/// Beide Schnittstellen sind fast gleich gebaut, sie unterscheiden sich in Adressen und einzelnen Feldnamen. Die
/// Schnittstellen könnten auch Geräte steuern. Darum stehen hier nur die vier Adressen zum Lesen, und eine andere
/// lässt sich nicht aufrufen. Quellen und offene Punkte stehen in docs/plan-cloud.md.
/// </summary>
public sealed class Cloudzugang : ICloudzugang
{
    private sealed record Adressen(string Basis, string Token, string Firmen, string Anlagen, string Geraete,
        string Firmenfeld, int Anlagenseite, int? ProMinute);

    private static readonly Adressen Deye = new("https://eu1-developer.deyecloud.com", "/v1.0/account/token",
        "/v1.0/account/info", "/v1.0/station/list", "/v1.0/station/device", "companyId", 200, null);

    // Mehr als 50 Aufrufe pro Minute sperren den Zugang für zwei Minuten.
    private static readonly Adressen Solarman = new("https://globalapi.solarmanpv.com", "/account/v1.0/token",
        "/account/v1.0/info", "/station/v1.0/list", "/station/v1.0/device", "orgId", 50, 45);

    private const int Geraeteseite = 200;
    private const int Hoechstseiten = 200;
    private const int Hoechstantwort = 20_000_000;
    private static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly Adressen _adressen;
    private readonly HttpClient _netz;
    private readonly TimeProvider _uhr;
    private readonly Queue<DateTimeOffset> _aufrufe = [];
    private readonly SemaphoreSlim _schlange = new(1);

    public Cloudzugang(Cloudanbieter anbieter)
        // Ohne Umleitung: Die Anmeldung geht nur an die feste Adresse.
        : this(anbieter, new HttpClientHandler { AllowAutoRedirect = false }, TimeProvider.System)
    {
    }

    /// <summary>Für Tests, ohne echtes Netz.</summary>
    internal Cloudzugang(Cloudanbieter anbieter, HttpMessageHandler netz, TimeProvider uhr)
    {
        Anbieter = anbieter;
        _adressen = anbieter == Cloudanbieter.Deye ? Deye : Solarman;
        _uhr = uhr;
        _netz = new HttpClient(netz)
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = Hoechstantwort,
        };
        _netz.DefaultRequestHeaders.Add("User-Agent", "Wechselrichter-Assistent");
    }

    public Cloudanbieter Anbieter { get; }

    private string Name => Anbieter == Cloudanbieter.Deye ? "Deye Cloud" : "Solarman";

    public async Task<Cloudantwort> MeldeAn(Cloudanmeldung anmeldung, Cloudfirma? firma, CancellationToken ende)
    {
        if (firma is null)
        {
            // Erst ohne Firma: Nur so ist zu erfahren, zu welchen Firmen der Benutzer gehört.
            var privat = await HoleToken(anmeldung, null, ende);
            var firmen = await Firmen(privat, ende);
            if (firmen.Count != 1)
            {
                return firmen.Count == 0 ? new Cloudantwort(privat, []) : new Cloudantwort(null, firmen);
            }

            firma = firmen[0];
        }

        return new Cloudantwort(await HoleToken(anmeldung, firma, ende), []);
    }

    public async Task<IReadOnlyList<Cloudanlage>> Anlagen(Cloudsitzung sitzung, CancellationToken ende)
    {
        var liste = await Seiten(_adressen.Anlagen, "stationList", _adressen.Anlagenseite, sitzung,
            () => Rumpf(sitzung), ende);
        return
        [
            .. liste.Select(a => (Id: Ganzzahl(a, "id"), Anlage: a)).Where(z => z.Id is not null)
                .DistinctBy(z => z.Id).Select(z => LiesAnlage(z.Id!.Value, z.Anlage)),
        ];
    }

    public async Task<IReadOnlyList<string>> Wechselrichter(Cloudsitzung sitzung, long anlageId, CancellationToken ende)
    {
        var liste = await Seiten(_adressen.Geraete, "deviceListItems", Geraeteseite, sitzung, () =>
        {
            var rumpf = Rumpf(sitzung);
            if (Anbieter == Cloudanbieter.Deye)
            {
                rumpf["stationIds"] = new JsonArray(anlageId);
            }
            else
            {
                rumpf["stationId"] = anlageId;
            }

            return rumpf;
        }, ende);
        return
        [
            .. liste.Where(g => Text(g, "deviceType") == "INVERTER").Select(g => Text(g, "deviceSn"))
                .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    private async Task<Cloudsitzung> HoleToken(Cloudanmeldung a, Cloudfirma? firma, CancellationToken ende)
    {
        var rumpf = new JsonObject
        {
            ["appSecret"] = a.AppSecret,
            [a.Benutzer.Contains('@') ? "email" : "username"] = a.Benutzer,
            ["password"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(a.Passwort))),
        };
        if (firma is not null)
        {
            rumpf[_adressen.Firmenfeld] = firma.Id;
        }

        using var antwort = await Frage($"{_adressen.Token}?appId={Uri.EscapeDataString(a.AppId)}", rumpf, null, ende);
        var wurzel = antwort.RootElement;
        var token = Text(wurzel, "accessToken") is { Length: > 0 } t ? t : Text(wurzel, "access_token");
        // Deye zeigt den Token in einem Beispiel mit und in einem ohne dieses Wort davor.
        const string Vorsatz = "bearer ";
        if (token.StartsWith(Vorsatz, StringComparison.OrdinalIgnoreCase))
        {
            token = token[Vorsatz.Length..].Trim();
        }

        if (token.Length == 0 || token.Any(z => z is <= ' ' or > '~'))
        {
            throw Unbrauchbar();
        }

        var sekunden = Ganzzahl(wurzel, "expiresIn") ?? Ganzzahl(wurzel, "expires_in") ?? 0;
        // Ein unsinniger Wert darf die Rechnung nicht sprengen. Ohne Angabe gilt die Sitzung einen Tag.
        var dauer = sekunden is > 0 and < 366 * 86400 ? TimeSpan.FromSeconds(sekunden) : TimeSpan.FromDays(1);
        return new Cloudsitzung(token, _uhr.GetUtcNow() + dauer, firma, Ganzzahl(wurzel, "uid"));
    }

    private async Task<IReadOnlyList<Cloudfirma>> Firmen(Cloudsitzung sitzung, CancellationToken ende)
    {
        using var antwort = await Frage(_adressen.Firmen, Rumpf(sitzung), sitzung, ende);
        return
        [
            .. Liste(antwort.RootElement, "orgInfoList")
                .Select(f => (Id: Ganzzahl(f, "companyId"), Name: Text(f, "companyName")))
                .Where(f => f.Id is > 0).DistinctBy(f => f.Id)
                .Select(f => new Cloudfirma(f.Id!.Value, f.Name.Length > 0 ? f.Name : $"Firma {f.Id}")),
        ];
    }

    // Laut Solarman verlangen die Abfragen den Benutzer und bei einem Geschäftskonto die Firma. Deye kennt sie vom Token.
    private JsonObject Rumpf(Cloudsitzung sitzung)
    {
        var rumpf = new JsonObject();
        if (Anbieter == Cloudanbieter.Solarman)
        {
            if (sitzung.KontoId is { } konto)
            {
                rumpf["userId"] = konto;
            }

            if (sitzung.Firma is { } firma)
            {
                rumpf["companyId"] = firma.Id;
            }
        }

        return rumpf;
    }

    private async Task<List<JsonElement>> Seiten(string pfad, string feld, int groesse, Cloudsitzung sitzung,
        Func<JsonObject> baue, CancellationToken ende)
    {
        var alle = new List<JsonElement>();
        for (var seite = 1; seite <= Hoechstseiten; seite++)
        {
            var rumpf = baue();
            rumpf["page"] = seite;
            rumpf["size"] = groesse;
            using var antwort = await Frage(pfad, rumpf, sitzung, ende);
            var teil = Liste(antwort.RootElement, feld);
            alle.AddRange(teil.Select(e => e.Clone()));
            // Hält sich die Cloud nicht an die Grösse, sagt die Gesamtzahl, ob noch etwas kommt.
            if (teil.Count == 0 || (Ganzzahl(antwort.RootElement, "total") is { } gesamt
                    ? alle.Count >= gesamt : teil.Count < groesse))
            {
                return alle;
            }
        }

        // Lieber keine Liste als eine, der unbemerkt Anlagen fehlen.
        throw Unbrauchbar();
    }

    private async Task<JsonDocument> Frage(string pfad, JsonObject rumpf, Cloudsitzung? sitzung, CancellationToken ende)
    {
        await WarteAufPlatz(ende);
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ende);
        frist.CancelAfter(Wartezeit);
        using var anfrage = new HttpRequestMessage(HttpMethod.Post, _adressen.Basis + pfad);
        anfrage.Content = new StringContent(rumpf.ToJsonString(), Encoding.UTF8, "application/json");
        if (sitzung is not null)
        {
            anfrage.Headers.Authorization = new AuthenticationHeaderValue("bearer", sitzung.Token);
        }

        HttpStatusCode code;
        string text;
        try
        {
            using var antwort = await _netz.SendAsync(anfrage, frist.Token);
            code = antwort.StatusCode;
            text = await antwort.Content.ReadAsStringAsync(frist.Token);
        }
        catch (Exception e) when (e is HttpRequestException or IOException
                                  || (e is OperationCanceledException && !ende.IsCancellationRequested))
        {
            throw new CloudFehler($"Keine Verbindung zu {Name}. Prüfe, ob der Laptop im Internet ist, und versuche es nochmals.",
                grund: e);
        }

        JsonDocument? json = null;
        try
        {
            json = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            // Eine Fehlerseite statt einer Antwort. Der Code sagt genug.
        }

        if (code == HttpStatusCode.OK && json is { RootElement.ValueKind: JsonValueKind.Object }
            && Feld(json.RootElement, "success") is { ValueKind: JsonValueKind.True })
        {
            return json;
        }

        using (json)
        {
            throw Fehler(code, json is { RootElement.ValueKind: JsonValueKind.Object } ? json.RootElement : null,
                angemeldet: sitzung is not null);
        }
    }

    private async Task WarteAufPlatz(CancellationToken ende)
    {
        if (_adressen.ProMinute is not { } grenze)
        {
            return;
        }

        await _schlange.WaitAsync(ende);
        try
        {
            while (true)
            {
                var jetzt = _uhr.GetUtcNow();
                while (_aufrufe.TryPeek(out var alt) && jetzt - alt >= Minute)
                {
                    _aufrufe.Dequeue();
                }

                if (_aufrufe.Count < grenze)
                {
                    _aufrufe.Enqueue(jetzt);
                    return;
                }

                await Task.Delay(Minute - (jetzt - _aufrufe.Peek()), _uhr, ende);
            }
        }
        finally
        {
            _schlange.Release();
        }
    }

    // Die Nummern stehen in der Dokumentation von Solarman. Deye veröffentlicht keine, angenommen sind dieselben.
    private CloudFehler Fehler(HttpStatusCode http, JsonElement? antwort, bool angemeldet)
    {
        var code = antwort is { } a ? Text(a, "code") : "";
        var meldung = antwort is { } b ? Text(b, "msg") : "";
        if (code is "2101018" or "2101021")
        {
            return new CloudFehler($"{Name} kennt diese AppId nicht. Prüfe AppId und AppSecret.", neuAnmelden: true);
        }

        if (code is "2101010")
        {
            return new CloudFehler($"Das Kontingent an Abfragen bei {Name} ist aufgebraucht. Dort lässt es sich verlängern.");
        }

        if (code is "2101002" || http == HttpStatusCode.TooManyRequests)
        {
            return new CloudFehler($"Zu viele Abfragen bei {Name}. Warte ein paar Minuten und versuche es nochmals.");
        }

        if (code is "2101017" or "2101019" or "2101025" or "2101028" || http == HttpStatusCode.Unauthorized)
        {
            return new CloudFehler(angemeldet
                ? $"Die Anmeldung bei {Name} gilt nicht mehr. Melde dich nochmals an."
                : $"{Name} nimmt die Anmeldung nicht an. Prüfe AppId, AppSecret, Benutzer und Passwort.", neuAnmelden: true);
        }

        var grund = meldung.Length > 0 ? $"«{(meldung.Length > 120 ? meldung[..120] + "…" : meldung)}»"
            : http == HttpStatusCode.OK ? "ohne Begründung" : $"Fehler {(int)http}";
        return new CloudFehler($"{Name} hat die Abfrage abgelehnt: {grund}{(code.Length > 0 ? $", Nummer {code}" : "")}.");
    }

    private CloudFehler Unbrauchbar() => new($"Die Antwort von {Name} ist unbrauchbar. Versuche es später nochmals.");

    private static Cloudanlage LiesAnlage(long id, JsonElement a)
    {
        var name = Text(a, "name");
        return new Cloudanlage(id, name.Length > 0 ? name : $"Anlage {id}", Text(a, "ownerName"), Text(a, "contactPhone"),
            Text(a, "locationAddress"), Zahl(a, "generationPower"),
            Zahl(a, "batterySoc") is >= 0 and <= 100 and var soc ? soc : null,
            (Text(a, "connectionStatus") is { Length: > 0 } z ? z : Text(a, "networkStatus")) switch
            {
                "NORMAL" => Cloudzustand.Verbunden,
                "PARTIAL_OFFLINE" => Cloudzustand.TeilweiseOffline,
                "ALL_OFFLINE" => Cloudzustand.Offline,
                "NO_DEVICE" => Cloudzustand.OhneGeraet,
                _ => Cloudzustand.Unbekannt,
            }, Zeit(a, "lastUpdateTime"));
    }

    // Deye schreibt batterySOC, Solarman batterySoc.
    private static JsonElement? Feld(JsonElement e, string name)
    {
        foreach (var feld in e.ValueKind == JsonValueKind.Object ? e.EnumerateObject() : default)
        {
            if (feld.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return feld.Value;
            }
        }

        return null;
    }

    private static List<JsonElement> Liste(JsonElement e, string name) =>
        Feld(e, name) is { ValueKind: JsonValueKind.Array } liste ? [.. liste.EnumerateArray()] : [];

    // Steuerzeichen und Umbrüche haben in einem Namen nichts zu suchen.
    private static string Text(JsonElement e, string name) => Feld(e, name) switch
    {
        { ValueKind: JsonValueKind.String } t =>
            string.Join(' ', new string([.. t.GetString()!.Select(z => char.IsControl(z) ? ' ' : z)])
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)),
        { ValueKind: JsonValueKind.Number } t => t.GetRawText(),
        _ => "",
    };

    // Die Beispiele zeigen Zahlen einmal als Zahl und einmal als Text.
    private static double? Zahl(JsonElement e, string name) =>
        double.TryParse(Text(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var zahl)
        && double.IsFinite(zahl) ? zahl : null;

    private static long? Ganzzahl(JsonElement e, string name) =>
        long.TryParse(Text(e, name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var zahl) ? zahl : null;

    // Laut Beschreibung ein Datum als Text, in den Beispielen Sekunden seit 1970, teils mit Kommastellen.
    private static DateTimeOffset? Zeit(JsonElement e, string name)
    {
        if (Zahl(e, name) is { } sekunden)
        {
            return sekunden is > 0 and < 32_503_680_000 ? DateTimeOffset.FromUnixTimeSeconds((long)sekunden) : null;
        }

        return DateTimeOffset.TryParse(Text(e, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var zeit)
            ? zeit : null;
    }
}
