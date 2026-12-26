using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Merkt sich das Passwort nur, bis die App schliesst. Für Systeme ohne den Tresor von Windows.</summary>
public sealed class Sitzungstresor : IPasswortTresor
{
    private string? _passwort;

    public static IPasswortTresor Passend(Datenbank db) =>
        OperatingSystem.IsWindows() ? new PasswortTresor(db) : new Sitzungstresor();

    public void Merke(string passwort) => _passwort = passwort;

    public string? Lies() => _passwort;
}
