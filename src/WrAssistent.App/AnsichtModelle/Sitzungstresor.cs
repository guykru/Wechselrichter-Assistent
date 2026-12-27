using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Merkt sich das Passwort nur, bis die App schliesst. Für Systeme ohne eigenen Tresor.</summary>
public sealed class Sitzungstresor : IPasswortTresor
{
    private string? _passwort;

    public static IPasswortTresor Passend(Datenbank db, string zweck = "Sicherung") =>
        OperatingSystem.IsWindows() ? new PasswortTresor(db, zweck)
            : OperatingSystem.IsMacOS() ? new Schluesselbund(db, zweck)
            : new Sitzungstresor();

    public void Merke(string passwort) => _passwort = passwort;

    public string? Lies() => _passwort;
}
