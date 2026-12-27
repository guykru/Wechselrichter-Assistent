using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace WrAssistent.Daten;

/// <summary>
/// Bewahrt ein Geheimnis im Schlüsselbund des Mac auf, etwa das Passwort der Sicherung. Der Eintrag gehört zum Datenordner und kommt nie
/// in die Sicherung. Nach einem Update fragt macOS einmal nach, denn ohne Zertifikat von Apple gilt die neue Version
/// als anderes Programm.
/// </summary>
/// <remarks>
/// Die Aufrufe gelten bei Apple als veraltet. Der neuere Schlüsselbund verlangt eine App mit bezahltem Zertifikat.
/// </remarks>
/// <param name="zweck">Je Zweck ein eigener Eintrag.</param>
[SupportedOSPlatform("macos")]
public sealed class Schluesselbund(Datenbank db, string zweck = "Sicherung") : IPasswortTresor
{
    private const string Sicherheit = "/System/Library/Frameworks/Security.framework/Security";
    private const string Grundlage = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int NichtGefunden = -25300;

    // So steht der Eintrag auch in der Schlüsselbundverwaltung.
    private readonly byte[] _dienst =
        Encoding.UTF8.GetBytes($"Wechselrichter-Assistent {(zweck == "Sicherung" ? "Backup" : zweck)}");

    private readonly byte[] _konto = Encoding.UTF8.GetBytes(Path.GetDirectoryName(db.Pfad)!);

    public void Merke(string passwort)
    {
        // Ersetzen statt ändern: Der neue Eintrag gehört der laufenden Version, sie darf ihn ohne Nachfrage lesen.
        Entferne();
        var daten = Encoding.UTF8.GetBytes(passwort);
        try
        {
            Verlange(SecKeychainAddGenericPassword(0, (uint)_dienst.Length, _dienst, (uint)_konto.Length, _konto,
                (uint)daten.Length, daten, 0));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(daten);
        }
    }

    /// <summary>null, wenn nichts gespeichert ist oder der Benutzer den Zugriff ablehnt.</summary>
    public string? Lies()
    {
        if (SecKeychainFindGenericPassword(0, (uint)_dienst.Length, _dienst, (uint)_konto.Length, _konto,
            out var laenge, out var zeiger, 0) != 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(zeiger, (int)laenge);
        }
        finally
        {
            _ = SecKeychainItemFreeContent(0, zeiger);
        }
    }

    internal void Entferne()
    {
        // Ohne das Passwort zu verlangen, darum fragt macOS hier nicht nach.
        var stand = SecKeychainFindGenericPassword(0, (uint)_dienst.Length, _dienst, (uint)_konto.Length, _konto,
            0, 0, out var eintrag);
        if (stand == NichtGefunden)
        {
            return;
        }

        Verlange(stand);
        try
        {
            Verlange(SecKeychainItemDelete(eintrag));
        }
        finally
        {
            CFRelease(eintrag);
        }
    }

    private static void Verlange(int stand)
    {
        if (stand != 0)
        {
            throw new CryptographicException($"Der Schlüsselbund meldet den Fehler {stand}.");
        }
    }

    [DllImport(Sicherheit)]
    private static extern int SecKeychainAddGenericPassword(nint schluesselbund, uint dienstLaenge, byte[] dienst,
        uint kontoLaenge, byte[] konto, uint passwortLaenge, byte[] passwort, nint eintrag);

    [DllImport(Sicherheit)]
    private static extern int SecKeychainFindGenericPassword(nint schluesselbund, uint dienstLaenge, byte[] dienst,
        uint kontoLaenge, byte[] konto, out uint passwortLaenge, out nint passwort, nint eintrag);

    [DllImport(Sicherheit)]
    private static extern int SecKeychainFindGenericPassword(nint schluesselbund, uint dienstLaenge, byte[] dienst,
        uint kontoLaenge, byte[] konto, nint passwortLaenge, nint passwort, out nint eintrag);

    [DllImport(Sicherheit)]
    private static extern int SecKeychainItemDelete(nint eintrag);

    [DllImport(Sicherheit)]
    private static extern int SecKeychainItemFreeContent(nint merkmale, nint daten);

    [DllImport(Grundlage)]
    private static extern void CFRelease(nint objekt);
}
