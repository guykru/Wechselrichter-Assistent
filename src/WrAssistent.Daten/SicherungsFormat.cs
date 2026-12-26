using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WrAssistent.Daten;

internal record SicherungsDatei(string Name, long Groesse, string Sha256);

/// <summary>Der Inhalt von «inhalt.json».</summary>
internal record SicherungsManifest(int Format, DateTimeOffset Zeit, int SchemaVersion, int Anlagen,
    IReadOnlyList<SicherungsDatei> Dateien, IReadOnlyList<string> Fehlend);

/// <summary>
/// Das Format der Sicherungsdatei, gemeinsam für Sichern und Wiederherstellen.
/// Beschrieben in docs/sicherung-format.md; Änderungen gehören dorthin und erhöhen die Version.
/// </summary>
internal static partial class SicherungsFormat
{
    public const int Version = 1;
    public const string DatenbankName = "daten.db";
    public const string FotoPraefix = "fotos/";
    public const string InhaltName = "inhalt.json";

    /// <summary>
    /// Höchstens so viele Byte, ausgepackt und zusammengezählt. AES-GCM rechnet im Speicher: Das ZIP muss in ein
    /// einziges Feld passen, rund 2 GB. Beim Einlesen schützt dieselbe Grenze vor einem aufgeblähten ZIP.
    /// </summary>
    public static long HoechstGroesse => Array.MaxLength;

    // Reicht für einige hunderttausend Fotos.
    private const int HoechstLaengeInhalt = 64 * 1024 * 1024;

    private const int SaltLaenge = 16;
    private const int NonceLaenge = 12;
    private const int TagLaenge = 16;
    private const int KopfLaenge = 4 + SaltLaenge + NonceLaenge;
    private const int Runden = 600_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    private static ReadOnlySpan<byte> Kennung => "WRS1"u8;

    /// <summary>Verschlüsselt das ZIP <b>an Ort und Stelle</b>, damit es nur einmal im Speicher liegt.</summary>
    public static void Verschluessle(Stream ziel, Span<byte> zip, string passwort)
    {
        Span<byte> kopf = stackalloc byte[KopfLaenge];
        Kennung.CopyTo(kopf);
        RandomNumberGenerator.Fill(kopf[4..]); // Salt und Nonce, jedes Mal neu
        Span<byte> tag = stackalloc byte[TagLaenge];

        using (var aes = Aes(passwort, kopf.Slice(4, SaltLaenge)))
            aes.Encrypt(kopf[^NonceLaenge..], zip, zip, tag, kopf);

        ziel.Write(kopf);
        ziel.Write(zip);
        ziel.Write(tag);
    }

    /// <summary>Liefert das entschlüsselte ZIP.</summary>
    /// <exception cref="InvalidDataException">Keine Sicherung, abgeschnitten oder zu gross.</exception>
    /// <exception cref="AuthenticationTagMismatchException">Falsches Passwort oder veränderte Datei.</exception>
    public static byte[] Entschluessle(Stream quelle, string passwort)
    {
        var laenge = quelle.Length - KopfLaenge - TagLaenge;
        if (laenge < 0 || laenge > Array.MaxLength)
            throw new InvalidDataException("Die Datei hat nicht die Länge einer Sicherung.");

        Span<byte> kopf = stackalloc byte[KopfLaenge];
        quelle.ReadExactly(kopf);
        if (!kopf.StartsWith(Kennung))
            throw new InvalidDataException("Die Datei ist keine Sicherung dieser App.");
        var daten = new byte[laenge];
        quelle.ReadExactly(daten);
        Span<byte> tag = stackalloc byte[TagLaenge];
        quelle.ReadExactly(tag);

        using var aes = Aes(passwort, kopf.Slice(4, SaltLaenge));
        aes.Decrypt(kopf[^NonceLaenge..], daten, tag, daten, kopf);
        return daten;
    }

    public static void SchreibeInhalt(ZipArchive zip, SicherungsManifest inhalt)
    {
        using var strom = zip.CreateEntry(InhaltName).Open();
        JsonSerializer.Serialize(strom, inhalt, Json);
    }

    /// <summary>Liest «inhalt.json», ohne die Dateien zu prüfen.</summary>
    /// <exception cref="SicherungZuNeu">Das Format ist neuer, als diese App es kennt.</exception>
    public static SicherungsManifest LiesInhalt(ZipArchive zip)
    {
        var eintrag = zip.GetEntry(InhaltName)
            ?? throw new InvalidDataException($"In der Sicherung fehlt «{InhaltName}».");
        if (eintrag.Length > HoechstLaengeInhalt)
            throw new InvalidDataException($"«{InhaltName}» ist zu gross.");
        try
        {
            var json = new byte[eintrag.Length];
            using (var strom = eintrag.Open())
                strom.ReadExactly(json);

            // Zuerst nur die Version: Ein neueres Format darf anders aufgebaut sein.
            using (var dokument = JsonDocument.Parse(json))
            {
                if (dokument.RootElement.ValueKind == JsonValueKind.Object
                    && dokument.RootElement.TryGetProperty("format", out var format)
                    && format.ValueKind == JsonValueKind.Number
                    && format.TryGetInt32(out var version) && version > Version)
                    throw new SicherungZuNeu($"Die Sicherung hat das Format {version}, diese App kennt nur das " +
                        $"Format {Version}. Bitte die neuere Version der App verwenden.");
            }

            return JsonSerializer.Deserialize<SicherungsManifest>(json, Json)
                ?? throw new InvalidDataException($"«{InhaltName}» ist leer.");
        }
        catch (Exception e) when (e is JsonException or EndOfStreamException)
        {
            throw new InvalidDataException($"«{InhaltName}» ist nicht lesbar.", e);
        }
    }

    /// <summary>
    /// Prüft, dass das ZIP genau die aufgeführten Dateien mit richtiger Grösse und Prüfsumme enthält und
    /// keine anderen Namen als die Datenbank und Fotos vorkommen. So führt kein Eintrag aus dem Zielordner.
    /// </summary>
    public static SicherungsManifest PruefeInhalt(ZipArchive zip)
    {
        var inhalt = LiesInhalt(zip);
        if (inhalt.Format != Version)
            throw new InvalidDataException($"Unbekannte Formatversion {inhalt.Format}.");

        var erwartet = inhalt.Dateien.Select(d => d.Name).Append(InhaltName).Order(StringComparer.Ordinal);
        if (!zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal).SequenceEqual(erwartet)
            || inhalt.Dateien.DistinctBy(d => d.Name).Count() != inhalt.Dateien.Count
            || inhalt.Dateien.All(d => d.Name != DatenbankName))
            throw new InvalidDataException("Die Dateien in der Sicherung passen nicht zum Verzeichnis.");

        long gesamt = 0;
        foreach (var eintrag in zip.Entries)
        {
            if (eintrag.Length > HoechstGroesse - gesamt)
                throw new InvalidDataException("Die Sicherung ist ausgepackt zu gross.");
            gesamt += eintrag.Length;
        }

        foreach (var datei in inhalt.Dateien)
        {
            if (datei.Name != DatenbankName && !IstFotoName(datei.Name))
                throw new InvalidDataException($"Unerlaubter Dateiname in der Sicherung: «{datei.Name}».");

            var eintrag = zip.GetEntry(datei.Name)!;
            if (eintrag.Length != datei.Groesse || Pruefsumme(eintrag) != datei.Sha256)
                throw new InvalidDataException($"Die Prüfsumme von «{datei.Name}» stimmt nicht.");
        }

        return inhalt;
    }

    // Liest höchstens die angekündigte Länge, egal was im ZIP steckt.
    private static string? Pruefsumme(ZipArchiveEntry eintrag)
    {
        using var summe = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var strom = eintrag.Open();
        var block = new byte[128 * 1024];
        long gesamt = 0;
        int gelesen;
        while ((gelesen = strom.Read(block)) > 0)
        {
            gesamt += gelesen;
            if (gesamt > eintrag.Length)
                return null;
            summe.AppendData(block, 0, gelesen);
        }
        return gesamt == eintrag.Length ? Convert.ToHexStringLower(summe.GetHashAndReset()) : null;
    }

    // Nur Namen, wie FotoSpeicher sie vergibt. Das schliesst Pfade, Gerätenamen wie «CON» und Namen aus, die
    // sich nur in Gross- und Kleinschreibung unterscheiden.
    private static bool IstFotoName(string name) => Fotomuster().IsMatch(name);

    [GeneratedRegex(@"\Afotos/[0-9a-f]{32}\.(jpg|png)\z")]
    private static partial Regex Fotomuster();

    private static AesGcm Aes(string passwort, ReadOnlySpan<byte> salt)
    {
        // NFC: Ein «ü» ergibt denselben Schlüssel, egal wie der Rechner es zusammensetzt.
        var bytes = Encoding.UTF8.GetBytes(passwort.Normalize(NormalizationForm.FormC));
        var schluessel = Rfc2898DeriveBytes.Pbkdf2(bytes, salt, Runden, HashAlgorithmName.SHA256, 32);
        try
        {
            return new AesGcm(schluessel, TagLaenge);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            CryptographicOperations.ZeroMemory(schluessel);
        }
    }
}
