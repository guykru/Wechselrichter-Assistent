namespace WrAssistent.Daten;

/// <summary>
/// Tauscht Datenbank und Fotos gegen die vorbereiteten im Arbeitsordner, so dass ein Stromausfall an jeder
/// Stelle entweder den ganzen alten oder den ganzen neuen Stand ergibt.
/// </summary>
/// <remarks>
/// Alles liegt im selben Ordner, getauscht wird nur durch Umbenennen. Welche Richtung nach einem Abbruch gilt,
/// sagt allein der Name der Marke; auch der Wechsel der Richtung ist ein einziges Umbenennen.
/// <list type="number">
/// <item>Marke «zurueck» liegt da: Der alte Stand wandert nach «alt». Abbruch: Er kommt zurück.</item>
/// <item>Marke «fertigstellen» liegt da: Der neue Stand wandert aus «neu». Abbruch: Er wird fertig geholt.</item>
/// </list>
/// </remarks>
internal sealed class Datentausch(string ordner, Action<string>? haltepunkt = null)
{
    public const string ArbeitName = "wiederherstellung-arbeit";
    public const string FotoOrdnerName = "fotos";
    private const string MarkeZurueckName = "wiederherstellung-zurueck.marke";
    private const string MarkeFertigName = "wiederherstellung-fertigstellen.marke";

    /// <summary>Die Datenbank mit allem, was SQLite daneben legt. Ein liegen gebliebenes WAL würde die neue
    /// Datenbank beschädigen, darum gehört es zum Tausch.</summary>
    public static IReadOnlyList<string> DatenbankDateien { get; } =
    [
        SicherungsFormat.DatenbankName, SicherungsFormat.DatenbankName + "-wal",
        SicherungsFormat.DatenbankName + "-shm", SicherungsFormat.DatenbankName + "-journal",
    ];

    private static readonly string[] Namen = [.. DatenbankDateien, FotoOrdnerName];

    private readonly string _markeZurueck = Path.Combine(ordner, MarkeZurueckName);
    private readonly string _markeFertig = Path.Combine(ordner, MarkeFertigName);

    public string Arbeit { get; } = Path.Combine(ordner, ArbeitName);
    public string Neu => Path.Combine(Arbeit, "neu");
    private string Alt => Path.Combine(Arbeit, "alt");

    public static bool IstUnterbrochen(string ordner) =>
        File.Exists(Path.Combine(ordner, MarkeZurueckName)) || File.Exists(Path.Combine(ordner, MarkeFertigName));

    /// <summary>«Neu» muss vollständig und auf dem Datenträger sein. Bei einer Ausnahme gilt der alte Stand.</summary>
    public void Tausche()
    {
        try
        {
            Directory.CreateDirectory(Alt);
            LegeMarkeAn();
            Halt("Marke zurueck");
            Verschiebe(ordner, Alt);
            Versuche(() => File.Move(_markeZurueck, _markeFertig));
            Halt("Marke fertigstellen");
            StelleFertig();
        }
        catch (Exception e)
        {
            try
            {
                MacheRueckgaengig();
            }
            catch (Exception f)
            {
                throw new WiederherstellungFehler(
                    "Das Wiederherstellen ist gescheitert, und die bisherigen Daten liessen sich noch nicht " +
                    "zurückholen. Sie sind noch da. Bitte die App beenden und neu starten.",
                    new AggregateException(e, f));
            }
            throw;
        }
    }

    /// <summary>Beendet einen unterbrochenen Tausch und räumt den Arbeitsordner weg.</summary>
    public void SetzeFort()
    {
        if (File.Exists(_markeFertig))
            StelleFertig();
        else if (File.Exists(_markeZurueck))
            HoleAltenStandZurueck();
        RaeumeAuf();
    }

    /// <summary>Entfernt alles Entschlüsselte, aber nie, solange ein Tausch offen ist.</summary>
    public void RaeumeAuf()
    {
        if (!IstUnterbrochen(ordner) && Directory.Exists(Arbeit))
            Sicherung.LoescheWennMoeglich(() => Versuche(() => Directory.Delete(Arbeit, recursive: true)));
    }

    private void StelleFertig()
    {
        Verschiebe(Neu, ordner);
        if (!File.Exists(Path.Combine(ordner, SicherungsFormat.DatenbankName)))
            throw new WiederherstellungFehler("Die wiederhergestellte Datenbank fehlt. Der vorherige Stand liegt " +
                $"im Ordner «{Path.Combine(ordner, Wiederherstellung.VorherName)}».");
        Versuche(() => File.Delete(_markeFertig));
        Halt("Marke geloescht");
    }

    private void MacheRueckgaengig()
    {
        if (File.Exists(_markeFertig))
        {
            // Was in «neu» fehlt, ist schon am Ziel. Bis das zurück ist, gilt weiter «fertigstellen».
            foreach (var name in Namen)
            {
                if (!Path.Exists(Path.Combine(Neu, name)))
                    Verschiebe(name, ordner, Neu);
            }
            Versuche(() => File.Move(_markeFertig, _markeZurueck));
            Halt("Marke wieder zurueck");
        }
        if (File.Exists(_markeZurueck))
            HoleAltenStandZurueck();
    }

    private void HoleAltenStandZurueck()
    {
        Verschiebe(Alt, ordner);
        Versuche(() => File.Delete(_markeZurueck));
        Halt("Marke geloescht");
    }

    private void Verschiebe(string von, string nach)
    {
        foreach (var name in Namen)
            Verschiebe(name, von, nach);
    }

    private void Verschiebe(string name, string von, string nach)
    {
        var quelle = Path.Combine(von, name);
        var ziel = Path.Combine(nach, name);
        if (!Path.Exists(quelle))
            return;
        if (Path.Exists(ziel))
            throw new WiederherstellungFehler(
                $"«{name}» ist doppelt vorhanden, in «{von}» und in «{nach}». Es wurde nichts überschrieben.");
        Versuche(() =>
        {
            if (Directory.Exists(quelle))
                Directory.Move(quelle, ziel);
            else
                File.Move(quelle, ziel);
        });
        Halt($"{name} nach {Path.GetFileName(nach)}");
    }

    private void LegeMarkeAn()
    {
        using var strom = new FileStream(_markeZurueck, FileMode.Create, FileAccess.Write);
        strom.Write("Eine Wiederherstellung läuft. Diese Datei nicht löschen, die App braucht sie."u8);
        strom.Flush(flushToDisk: true);
    }

    private void Halt(string stelle) => haltepunkt?.Invoke(stelle);

    /// <summary>Virenscanner und Suchindex halten Dateien unter Windows oft nur für einen Augenblick.</summary>
    public static void Versuche(Action aktion)
    {
        for (var rest = 4; ; rest--)
        {
            try
            {
                aktion();
                return;
            }
            catch (Exception e) when (rest > 0 && e is (IOException or UnauthorizedAccessException)
                && e is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(150);
            }
        }
    }
}
