namespace WrAssistent.App;

/// <summary>
/// Wie die App heisst. Daran hängen Fenstertitel, Datenordner und die Sperre gegen einen zweiten Start: Die
/// Testversion läuft neben der normalen App und berührt deren Daten nie.
/// </summary>
public static class Anwendung
{
#if SCHREIBTEST
    public const string Name = "Wechselrichter-Assistent Schreibtest";

    public const bool KannSchreiben = true;
#else
    public const string Name = "Wechselrichter-Assistent";

    public const bool KannSchreiben = false;
#endif
}
