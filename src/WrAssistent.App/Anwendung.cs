namespace WrAssistent.App;

/// <summary>
/// Wie die App heisst. Daran hängen Fenstertitel, Datenordner und die Sperre gegen einen zweiten Start: Die
/// Testversion läuft neben der normalen App und berührt deren Daten nie.
/// </summary>
public static class Anwendung
{
    /// <summary>Die installierte Version, dreistellig wie beim Setup.</summary>
    public static Version Version { get; } = new(typeof(Anwendung).Assembly.GetName().Version!.ToString(3));

#if SCHREIBTEST
    public const string Name = "Wechselrichter-Assistent Schreibtest";

    /// <summary>Womit die Dateinamen der Backups beginnen. So mischen sie sich auch auf demselben Stick nicht.</summary>
    public const string Backupstamm = "wra-schreibtest";

    public const bool KannSchreiben = true;
#else
    public const string Name = "Wechselrichter-Assistent";

    /// <summary>Womit die Dateinamen der Backups beginnen.</summary>
    public const string Backupstamm = "wra";

    public const bool KannSchreiben = false;
#endif
}
