using System.Security.Cryptography;
using System.Text.Json;
using WrAssistent.Cloud;
using WrAssistent.Daten;

namespace WrAssistent.App;

/// <summary>Womit sich die App bei einem Anbieter meldet. Das Passwort gehört nicht dazu.</summary>
/// <param name="Sitzung">Null: Es braucht das Passwort nochmals.</param>
public sealed record Cloudkontodaten(string AppId, string AppSecret, string Benutzer, Cloudsitzung? Sitzung)
{
    public override string ToString() => nameof(Cloudkontodaten);
}

/// <summary>Die Anlagen eines Kontos, wie sie zuletzt abgerufen wurden.</summary>
public sealed record Cloudliste(IReadOnlyList<Cloudanlage> Anlagen, DateTimeOffset Zeit);

/// <summary>
/// Zugang zu Deye Cloud und Solarman. Er steht nur im Tresor, nie in der Datenbank, sonst käme er ins Backup. Die
/// abgerufenen Listen bleiben im Speicher, bis die App schliesst.
/// </summary>
public sealed class Cloudablage(IPasswortTresor tresor)
{
    private Dictionary<Cloudanbieter, Cloudkontodaten>? _konten;

    public Dictionary<Cloudanbieter, Cloudliste> Listen { get; } = [];

    public Cloudkontodaten? Lies(Cloudanbieter anbieter) => Konten.GetValueOrDefault(anbieter);

    /// <param name="daten">Null vergisst das Konto.</param>
    /// <returns>Falsch, wenn es nur bis zum Schliessen der App gilt.</returns>
    public bool Merke(Cloudanbieter anbieter, Cloudkontodaten? daten)
    {
        if (daten is null)
        {
            Konten.Remove(anbieter);
            Listen.Remove(anbieter);
        }
        else
        {
            Konten[anbieter] = daten;
        }

        try
        {
            tresor.Merke(JsonSerializer.Serialize(Konten));
            return tresor is not AnsichtModelle.Sitzungstresor;
        }
        catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private Dictionary<Cloudanbieter, Cloudkontodaten> Konten => _konten ??= LiesTresor();

    private Dictionary<Cloudanbieter, Cloudkontodaten> LiesTresor()
    {
        try
        {
            return tresor.Lies() is { Length: > 0 } text
                ? JsonSerializer.Deserialize<Dictionary<Cloudanbieter, Cloudkontodaten>>(text) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
