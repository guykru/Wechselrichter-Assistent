using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace WrAssistent.Daten;

/// <summary>Bewahrt ein Geheimnis auf, etwa das Passwort der Sicherung, damit sie täglich ohne Nachfrage läuft.</summary>
public interface IPasswortTresor
{
    void Merke(string passwort);
    string? Lies();
}

/// <summary>
/// Mit Windows DPAPI geschützt, lesbar nur für denselben Benutzer auf demselben Rechner. Die Datei liegt neben
/// der Datenbank und kommt nie in die Sicherung.
/// </summary>
/// <param name="zweck">Je Zweck eine eigene Datei. Sie heisst so, klein geschrieben.</param>
[SupportedOSPlatform("windows")]
public class PasswortTresor(Datenbank db, string zweck = "Sicherung") : IPasswortTresor
{
    // Trennt den Eintrag von anderen DPAPI-Daten des Benutzers; kein Geheimnis.
    private readonly byte[] _entropie = Encoding.UTF8.GetBytes($"Wechselrichter-Assistent/{zweck}/1");

    private readonly string _datei =
        Path.Combine(Path.GetDirectoryName(db.Pfad)!, $"{zweck.ToLowerInvariant()}.tresor");

    public void Merke(string passwort)
    {
        var geschuetzt = ProtectedData.Protect(Encoding.UTF8.GetBytes(passwort), _entropie,
            DataProtectionScope.CurrentUser);
        var neu = _datei + ".neu";
        File.WriteAllBytes(neu, geschuetzt);
        File.Move(neu, _datei, overwrite: true);
    }

    /// <summary>null, wenn nichts gespeichert ist oder es sich nicht mehr lesen lässt.</summary>
    public string? Lies()
    {
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(_datei), _entropie,
                DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }
}
