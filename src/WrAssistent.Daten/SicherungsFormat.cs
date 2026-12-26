using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WrAssistent.Daten;

internal record SicherungsDatei(string Name, long Groesse, string Sha256);

/// <summary>Der Inhalt von «inhalt.json».</summary>
internal record SicherungsManifest(int Format, DateTimeOffset Zeit, int SchemaVersion, int Anlagen,
    IReadOnlyList<SicherungsDatei> Dateien, IReadOnlyList<string> Fehlend);

/// <summary>
/// Das Format der Sicherungsdatei, gemeinsam für Sichern und Wiederherstellen.
/// Beschrieben in docs/sicherung-format.md; Änderungen gehören dorthin und erhöhen die Version.
/// </summary>
internal static class SicherungsFormat
{
    public const int Version = 1;
    public const string DatenbankName = "daten.db";
    public const string FotoPraefix = "fotos/";
    public const string InhaltName = "inhalt.json";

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
    public static SicherungsManifest LiesInhalt(ZipArchive zip)
    {
        var eintrag = zip.GetEntry(InhaltName)
            ?? throw new InvalidDataException($"In der Sicherung fehlt «{InhaltName}».");
        using var strom = eintrag.Open();
        try
        {
            return JsonSerializer.Deserialize<SicherungsManifest>(strom, Json)
                ?? throw new InvalidDataException($"«{InhaltName}» ist leer.");
        }
        catch (JsonException e)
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

        foreach (var datei in inhalt.Dateien)
        {
            if (datei.Name != DatenbankName && !IstFotoName(datei.Name))
                throw new InvalidDataException($"Unerlaubter Dateiname in der Sicherung: «{datei.Name}».");

            var eintrag = zip.GetEntry(datei.Name)!;
            using var strom = eintrag.Open();
            if (eintrag.Length != datei.Groesse
                || Convert.ToHexStringLower(SHA256.HashData(strom)) != datei.Sha256)
                throw new InvalidDataException($"Die Prüfsumme von «{datei.Name}» stimmt nicht.");
        }

        return inhalt;
    }

    private static bool IstFotoName(string name)
    {
        if (!name.StartsWith(FotoPraefix, StringComparison.Ordinal))
            return false;
        var rest = name[FotoPraefix.Length..];
        return rest is not ("" or "." or "..") && rest.IndexOfAny(['/', '\\', ':']) < 0;
    }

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
