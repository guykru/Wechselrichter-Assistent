using System.Globalization;
using System.Text.RegularExpressions;

namespace WrAssistent.Daten;

public enum Altkopieart { VorUmstellung, VorWiederherstellung }

/// <summary>Ein früherer Stand auf diesem Laptop, unverschlüsselt und mit Kundendaten.</summary>
public record Altkopie(string Pfad, DateTime Zeit, Altkopieart Art);

/// <summary>Die Kopien im Datenordner, die vor einer Umstellung oder Wiederherstellung entstanden sind.</summary>
public partial class Altkopien(string ordner)
{
    internal const string UmstellungName = "vor-umstellung";

    // Die zweite ist für den Fall, dass zwei Versionen kurz nacheinander kommen.
    private const int Behalten = 2;
    private const string Zeitmuster = "yyyy-MM-dd_HHmmss";

    internal string Umstellungen => Path.Combine(ordner, UmstellungName);

    /// <summary>Die neuste zuerst. Fremde Dateien und Ordner zählen nicht.</summary>
    public IReadOnlyList<Altkopie> Alle()
    {
        var vorher = Path.Combine(ordner, Wiederherstellung.VorherName);
        return
        [
            .. Dateien(Umstellungen).Concat(Directory.Exists(vorher)
                    ? Directory.GetDirectories(vorher).Where(p => Wiederherstellung.IstStand(Path.GetFileName(p))
                            || Beiseitename().IsMatch(Path.GetFileName(p)))
                        .Select(p => new Altkopie(p, Wiederherstellung.IstStand(Path.GetFileName(p))
                            ? Zeit(Path.GetFileName(p)) : Directory.GetCreationTime(p), Altkopieart.VorWiederherstellung))
                    : [])
                .OrderByDescending(k => k.Zeit),
        ];
    }

    /// <exception cref="IOException">Eine Datei ist noch offen. Alles andere ist gelöscht.</exception>
    public void LoescheAlle()
    {
        var geblieben = new List<string>();
        Exception? ursache = null;
        foreach (var kopie in Alle())
        {
            try
            {
                if (kopie.Art == Altkopieart.VorUmstellung)
                    File.Delete(kopie.Pfad);
                else
                    Directory.Delete(kopie.Pfad, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                geblieben.Add(kopie.Pfad);
                ursache = e;
            }
        }

        if (geblieben.Count > 0)
            throw new IOException($"{string.Join(", ", geblieben)} ({ursache!.Message})", ursache);
    }

    /// <summary>Kopiert die Datenbank, bevor sie auf ein neues Schema kommt. Räumt danach die ältesten weg.</summary>
    internal void KopiereVorUmstellung(Datenbank db, int version)
    {
        Directory.CreateDirectory(Umstellungen);
        var ziel = Path.Combine(Umstellungen,
            $"stand-{version}_{DateTime.Now.ToString(Zeitmuster, CultureInfo.InvariantCulture)}.db");
        // Erst fertig unter dem endgültigen Namen: Eine halbe Kopie gälte sonst als Rettung.
        var vorlaeufig = Path.Combine(Umstellungen, "neu.tmp");
        try
        {
            LoescheReste();
            db.Schnappschuss(vorlaeufig);
            using (var datei = new FileStream(vorlaeufig, FileMode.Open, FileAccess.ReadWrite))
                datei.Flush(flushToDisk: true);
            File.Move(vorlaeufig, ziel, overwrite: true);
        }
        catch
        {
            Sicherung.LoescheWennMoeglich(LoescheReste);
            throw;
        }

        foreach (var alt in Dateien(Umstellungen).Where(k => k.Pfad != ziel).OrderByDescending(k => k.Zeit)
                     .Skip(Behalten - 1))
            Sicherung.LoescheWennMoeglich(() => File.Delete(alt.Pfad));
    }

    // Auch das Journal einer abgebrochenen Kopie enthält Kundendaten.
    private void LoescheReste()
    {
        foreach (var rest in Directory.GetFiles(Umstellungen, "neu.tmp*"))
            File.Delete(rest);
    }

    private static List<Altkopie> Dateien(string sammlung) => !Directory.Exists(sammlung) ? [] :
    [
        .. Directory.GetFiles(sammlung).Select(p => (Pfad: p, Treffer: Kopiename().Match(Path.GetFileName(p))))
            .Where(d => d.Treffer.Success)
            .Select(d => new Altkopie(d.Pfad, d.Treffer.Groups[1].Success
                ? Zeit(d.Treffer.Groups[1].Value) : File.GetLastWriteTime(d.Pfad), Altkopieart.VorUmstellung)),
    ];

    // Unmögliche Daten wie der 31. Februar machen die Kopie nicht unsichtbar, sie ist dann einfach alt.
    private static DateTime Zeit(string text) => DateTime.TryParseExact(text, Zeitmuster, CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var zeit) ? zeit : DateTime.MinValue;

    [GeneratedRegex(@"\A(?:stand-[0-9]+_([0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{6})\.db|neu\.tmp.*)\z")]
    private static partial Regex Kopiename();

    // Was nach einer Störung doppelt war, siehe Datentausch.
    [GeneratedRegex(@"\Adoppelt-[0-9]+\z")]
    private static partial Regex Beiseitename();
}
