using System.Text;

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
/// In der Marke steht, was es vor dem Tausch gab. Fehlt davon beim Zurückholen etwas, hält die App an, statt leer
/// zu beginnen.
/// </remarks>
internal sealed class Datentausch(string ordner, Action<string>? haltepunkt = null)
{
    public const string ArbeitName = "wiederherstellung-arbeit";
    public const string FotoOrdnerName = "fotos";
    private const string MarkeZurueckName = "wiederherstellung-zurueck.marke";
    private const string VorhandenZeile = "Vorhanden: ";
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
    private string Vorherige => Path.Combine(ordner, Wiederherstellung.VorherName);

    public static bool IstUnterbrochen(string ordner) =>
        File.Exists(Path.Combine(ordner, MarkeZurueckName)) || File.Exists(Path.Combine(ordner, MarkeFertigName));

    /// <summary>
    /// «Neu» muss vollständig und auf dem Datenträger sein. Nach einer Ausnahme gilt der alte Stand, ausser
    /// <see cref="IstUnterbrochen"/> ist wahr: Dann liess er sich nicht zurückholen, und erst
    /// <see cref="SetzeFort"/> ergibt den ganzen alten oder den ganzen neuen Stand, je nach Marke.
    /// </summary>
    public void Tausche()
    {
        // Reste in «alt» kämen beim Zurückholen für den bisherigen Stand daher.
        if (Directory.Exists(Alt) && Directory.EnumerateFileSystemEntries(Alt).Any())
            throw new WiederherstellungFehler($"Im Ordner «{Alt}» liegen noch Reste. Es wurde nichts verändert.");
        Directory.CreateDirectory(Alt);
        try
        {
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
                    "Das Wiederherstellen ist mittendrin stehen geblieben. Verloren ist nichts. Bitte die App " +
                    "beenden und neu starten. " + (File.Exists(_markeFertig)
                        ? $"Danach gilt der wiederhergestellte Stand, der bisherige liegt unter «{Vorherige}»."
                        : "Danach gilt der bisherige Stand."),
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
            Sicherung.LoescheWennMoeglich(() =>
            {
                Halt("Aufraeumen");
                Loesche(Arbeit);
            });
    }

    /// <summary>
    /// Nimmt einen abgelegten Stand zuerst aus der Sammlung und löscht erst dann: Unter einem gültigen Namen
    /// liegt so nie etwas Halbes. Gelöscht wird er mit dem Arbeitsordner.
    /// </summary>
    public void Verwirf(string stand) => Sicherung.LoescheWennMoeglich(() =>
    {
        Directory.CreateDirectory(Arbeit);
        Versuche(() => Directory.Move(stand, Path.Combine(Arbeit, "weg-" + Path.GetFileName(stand))));
    });

    // So viel wie möglich, auch wenn eine Datei klemmt: Es sind entschlüsselte Daten.
    private static void Loesche(string pfad)
    {
        var alles = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var eintrag in new DirectoryInfo(pfad).GetFileSystemInfos("*", alles))
        {
            Sicherung.LoescheWennMoeglich(() =>
            {
                // Windows löscht nichts Schreibgeschütztes.
                if (eintrag.Attributes.HasFlag(FileAttributes.ReadOnly))
                    eintrag.Attributes &= ~FileAttributes.ReadOnly;
                if (eintrag is FileInfo)
                    eintrag.Delete();
            });
        }
        Versuche(() => Directory.Delete(pfad, recursive: true));
    }

    private void StelleFertig()
    {
        Verschiebe(Neu, ordner);
        // «neu» enthält immer beides, siehe Wiederherstellung.
        PruefeVollstaendig([SicherungsFormat.DatenbankName, FotoOrdnerName]);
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
        var vorhanden = LiesMarke();
        // Solange diese Marke gilt, liegt am Ziel nie etwas vom neuen Stand. Ist etwas doppelt, stammt das in «alt»
        // also von früher. Die erste Fassung der App konnte so stecken bleiben; ihre Marke nennt keine Namen.
        var reste = Namen.Any(n => Path.Exists(Path.Combine(Alt, n)) && Path.Exists(Path.Combine(ordner, n)));
        var hatDatenbank = File.Exists(Path.Combine(ordner, SicherungsFormat.DatenbankName));
        string? beiseite = null;
        foreach (var name in Namen.Where(n => Path.Exists(Path.Combine(Alt, n))))
        {
            var fremd = Path.Exists(Path.Combine(ordner, name)) || (vorhanden is not null
                ? !vorhanden.Contains(name)
                : reste && hatDatenbank && name != FotoOrdnerName);
            Verschiebe(name, Alt, fremd ? beiseite ??= LegeBeiseiteOrdnerAn() : ordner);
        }

        PruefeVollstaendig(vorhanden is not null
            ? vorhanden.Where(n => n is SicherungsFormat.DatenbankName or FotoOrdnerName)
            : NeusterStand() is null ? [] : [SicherungsFormat.DatenbankName]);
        Versuche(() => File.Delete(_markeZurueck));
        Halt("Marke geloescht");
    }

    // Unklares wird weder gelöscht noch neben die Datenbank gelegt.
    private string LegeBeiseiteOrdnerAn()
    {
        var nummer = 1;
        while (Path.Exists(Path.Combine(Vorherige, $"doppelt-{nummer}")))
            nummer++;
        return Directory.CreateDirectory(Path.Combine(Vorherige, $"doppelt-{nummer}")).FullName;
    }

    private string? NeusterStand() => Directory.Exists(Vorherige)
        ? Directory.GetDirectories(Vorherige).Where(p => Wiederherstellung.IstStand(Path.GetFileName(p)))
            .MaxBy(p => Path.GetFileName(p), StringComparer.Ordinal)
        : null;

    // Fehlt etwas, etwa weil jemand den Arbeitsordner gelöscht hat, darf die App nicht leer beginnen.
    private void PruefeVollstaendig(IEnumerable<string> namen)
    {
        var fehlt = namen.Where(n => !Path.Exists(Path.Combine(ordner, n))).ToList();
        if (fehlt.Count > 0)
            throw new WiederherstellungFehler(
                "Eine Wiederherstellung wurde unterbrochen, und seither fehlt: " + string.Join(", ", fehlt) +
                $". Eine Kopie des früheren Stands liegt unter «{NeusterStand() ?? Vorherige}». Bitte die App " +
                $"schliessen, «daten.db» und den Ordner «fotos» von dort nach «{ordner}» kopieren (fehlt «fotos», " +
                "einen leeren Ordner anlegen) und die App neu starten.");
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

    // Erst fertig geschrieben unter dem gültigen Namen, damit nie eine halbe Marke gilt.
    private void LegeMarkeAn()
    {
        var fotos = Path.Combine(ordner, FotoOrdnerName);
        // Ein leerer Fotoordner zählt nicht: Fehlt er später, ist nichts verloren.
        var vorhanden = Namen.Where(n => Path.Exists(Path.Combine(ordner, n)))
            .Where(n => n != FotoOrdnerName || Directory.EnumerateFileSystemEntries(fotos).Any());
        var entwurf = Path.Combine(Arbeit, "marke");
        using (var strom = new FileStream(entwurf, FileMode.Create, FileAccess.Write))
        {
            strom.Write(Encoding.UTF8.GetBytes(
                "Eine Wiederherstellung läuft. Diese Datei nicht löschen, die App braucht sie.\n" +
                VorhandenZeile + string.Join('|', vorhanden) + "\n"));
            strom.Flush(flushToDisk: true);
        }
        Versuche(() => File.Move(entwurf, _markeZurueck));
    }

    /// <summary>Was es vor dem Tausch gab. null bei einer Marke der ersten Fassung, die das nicht nennt.</summary>
    private HashSet<string>? LiesMarke()
    {
        var zeile = File.ReadLines(_markeZurueck).FirstOrDefault(z => z.StartsWith(VorhandenZeile, StringComparison.Ordinal));
        return zeile?[VorhandenZeile.Length..].Split('|', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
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
