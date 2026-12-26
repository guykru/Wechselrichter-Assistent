namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Arbeit, die weiterläuft, auch wenn ihre Seite schon zu ist. Es gibt höchstens eine.</summary>
/// <param name="warnung">Was verloren geht, wenn man die App jetzt schliesst.</param>
public sealed class Vorgang(string warnung)
{
    public string Warnung { get; set; } = warnung;

    /// <summary>Der Eintrag im Änderungsbuch, solange sein Ergebnis noch aussteht.</summary>
    public Guid? Eintrag { get; set; }
}
