using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App;

/// <summary>
/// Das Passwort, das der Wechselrichter vor dem Einstellen verlangt. Die App bringt keines mit, der Installateur tippt es
/// einmal ein. Es steht nur im Tresor dieses Laptops, nie in der Datenbank, sonst käme es ins Backup.
/// </summary>
public sealed class Geraetepasswort(IPasswortTresor tresor)
{
    // Nach dem ersten Lesen aus dem Speicher: Der Mac fragt sonst vielleicht jedes Mal nach.
    private string? _passwort;

    /// <summary>Falsch, wenn dieser Rechner es nur bis zum Schliessen der App behält.</summary>
    public bool BleibtErhalten => tresor is not Sitzungstresor;

    /// <summary>Null, wenn keines gespeichert ist oder es sich nicht mehr lesen lässt.</summary>
    public string? Lies() => _passwort ??= tresor.Lies() is { Length: > 0 } passwort ? passwort : null;

    public void Merke(string passwort)
    {
        tresor.Merke(passwort);
        _passwort = passwort;
    }

    public void Vergiss()
    {
        tresor.Merke("");
        _passwort = null;
    }
}
