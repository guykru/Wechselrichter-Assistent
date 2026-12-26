using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace WrAssistent.Daten;

/// <summary>Bewahrt das Passwort der Sicherung auf, damit die tägliche Sicherung ohne Nachfrage läuft.</summary>
public interface IPasswortTresor
{
    void Merke(string passwort);
    string? Lies();
}

/// <summary>
/// Mit Windows DPAPI geschützt, lesbar nur für denselben Benutzer auf demselben Rechner. Die Datei liegt neben
/// der Datenbank und kommt nie in die Sicherung.
/// </summary>
[SupportedOSPlatform("windows")]
public class PasswortTresor(Datenbank db) : IPasswortTresor
{
    // Trennt den Eintrag von anderen DPAPI-Daten des Benutzers; kein Geheimnis.
    private static readonly byte[] Entropie = "Wechselrichter-Assistent/Sicherung/1"u8.ToArray();

    private readonly string _datei = Path.Combine(Path.GetDirectoryName(db.Pfad)!, "sicherung.tresor");

    public void Merke(string passwort)
    {
        var geschuetzt = ProtectedData.Protect(Encoding.UTF8.GetBytes(passwort), Entropie,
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
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(_datei), Entropie,
                DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }
}
