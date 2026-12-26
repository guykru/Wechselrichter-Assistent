using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>
/// Bei Erfolg liegt unter «Pfad» eine zurückgelesene und geprüfte Sicherung. «Warnungen» nennt, was darin
/// fehlt oder auffällig ist, und soll angezeigt werden.
/// </summary>
public record SicherungsErgebnis(bool Erfolg, string? Pfad, int Anlagen, string? Fehler,
    IReadOnlyList<string>? Warnungen = null);

/// <summary>Verschlüsselte Sicherung von Datenbank und Fotos in einen Ordner.</summary>
public partial class Sicherung(Datenbank db, string fotoOrdner, TimeProvider uhr)
{
    public const string SchluesselZielordner = "sicherung.zielordner";

    /// <summary>Ortszeit mit Offset im Format «O».</summary>
    public const string SchluesselLetzteSicherung = "sicherung.letzte";

    private const int Mindestlaenge = 10;
    private const int Behalten = 30;
    private const string Zeitmuster = "yyyyMMdd-HHmmss";

    // AES-GCM rechnet im Speicher: Das ZIP muss in ein einziges Feld passen, rund 2 GB.
    internal long HoechstGroesse { get; set; } = Array.MaxLength;

    /// <summary>Nur für Tests: verändert die geschriebene Datei vor dem Zurücklesen.</summary>
    internal Action<string>? VorDerPruefung { get; set; }

    /// <summary>Eine Sicherung ist fällig, wenn heute, nach lokalem Datum, noch keine gelungen ist.</summary>
    public bool IstFaellig(DateTimeOffset? letzteErfolgreiche) =>
        // «ungleich» statt «früher»: Nach einer verstellten Uhr bliebe die Sicherung sonst lange aus.
        letzteErfolgreiche is not { } letzte
        || TimeZoneInfo.ConvertTime(letzte, uhr.LocalTimeZone).Date != uhr.GetLocalNow().Date;

    /// <exception cref="ArgumentException">Das Passwort ist leer oder kürzer als 10 Zeichen.</exception>
    public SicherungsErgebnis Erstelle(string zielordner, string passwort)
    {
        PruefePasswort(passwort);
        try
        {
            return Sichere(zielordner, passwort);
        }
        // Alles andere meldet das Ergebnis: Eine gescheiterte Sicherung darf die App nicht beenden.
        catch (Exception e)
        {
            return new(false, null, 0, $"Die Sicherung nach «{zielordner}» ist fehlgeschlagen: {Grund(e)}");
        }
    }

    private static void PruefePasswort(string passwort)
    {
        if (string.IsNullOrWhiteSpace(passwort)
            || passwort.Normalize(NormalizationForm.FormC).EnumerateRunes().Count() < Mindestlaenge)
            throw new ArgumentException($"Das Passwort braucht mindestens {Mindestlaenge} Zeichen.",
                nameof(passwort));
    }

    private SicherungsErgebnis Sichere(string zielordner, string passwort)
    {
        if (string.IsNullOrWhiteSpace(zielordner) || zielordner.Contains('\0'))
            throw new SicherungsAbbruch("Der Ordnerpfad ist ungültig.");
        var ordner = Path.GetFullPath(zielordner);
        // Nie anlegen: Fehlt der USB-Stick, entstünde sonst ein gleichnamiger Ordner auf dem Laptop.
        if (!Directory.Exists(ordner))
            throw new SicherungsAbbruch("Der Ordner ist nicht erreichbar. Ist der Datenträger eingesteckt?");

        var jetzt = uhr.GetLocalNow();
        var warnungen = new List<string>();
        // Unverschlüsseltes liegt nur neben der Datenbank, nie im Zielordner.
        var arbeit = Path.Combine(Path.GetDirectoryName(db.Pfad)!, $"sicherung-arbeit-{Guid.NewGuid():N}");
        var vorlaeufig = Path.Combine(ordner, $"wra-{Guid.NewGuid():N}.tmp");
        try
        {
            RaeumeArbeitsordnerAuf();
            Directory.CreateDirectory(arbeit);
            var kopie = Path.Combine(arbeit, SicherungsFormat.DatenbankName);
            var anlagen = db.Schnappschuss(kopie);

            var zip = Packe(kopie, anlagen, jetzt, warnungen);
            using (var strom = new FileStream(vorlaeufig, FileMode.CreateNew, FileAccess.Write))
            {
                SicherungsFormat.Verschluessle(strom, zip.GetBuffer().AsSpan(0, (int)zip.Length), passwort);
                strom.Flush(flushToDisk: true);
            }
            zip.SetLength(0);
            zip.Capacity = 0; // vor dem Zurücklesen freigeben

            VorDerPruefung?.Invoke(vorlaeufig);
            Pruefe(vorlaeufig, passwort, Path.Combine(arbeit, "pruefung.db"), anlagen);

            var ziel = Benenne(vorlaeufig, ordner, jetzt.DateTime);
            RaeumeAuf(ordner, ziel, warnungen);
            Merke(ordner, jetzt, warnungen);
            return new(true, ziel, anlagen, null, warnungen.Count > 0 ? warnungen : null);
        }
        finally
        {
            LoescheWennMoeglich(() => File.Delete(vorlaeufig));
            LoescheWennMoeglich(() => Directory.Delete(arbeit, recursive: true));
        }
    }

    // Reste nach einem Absturz. Erst nach einem Tag, damit keine laufende Sicherung betroffen ist.
    private void RaeumeArbeitsordnerAuf()
    {
        var grenze = uhr.GetUtcNow().UtcDateTime.AddDays(-1);
        foreach (var rest in Directory.EnumerateDirectories(Path.GetDirectoryName(db.Pfad)!, "sicherung-arbeit-*"))
        {
            if (Directory.GetLastWriteTimeUtc(rest) < grenze)
                LoescheWennMoeglich(() => Directory.Delete(rest, recursive: true));
        }
    }

    private MemoryStream Packe(string kopie, int anlagen, DateTimeOffset jetzt, List<string> warnungen)
    {
        // Gepackt wird, was der Schnappschuss aufführt, nicht was gerade im Ordner liegt.
        var (schema, fotos) = LiesSchnappschuss(kopie);

        // Die Grösse vorab: So wird der Speicher nur einmal angefordert und Zu-Grosses früh abgelehnt.
        const int JeDatei = 1024; // Verwaltung in ZIP und inhalt.json, grosszügig
        var groesse = new FileInfo(kopie).Length * 101 / 100 + 64 * 1024;
        foreach (var foto in fotos)
        {
            var datei = new FileInfo(foto.Pfad);
            groesse += JeDatei + (datei.Exists ? datei.Length : 0);
        }
        if (groesse > HoechstGroesse)
            throw new SicherungsAbbruch(ZuGross);

        var puffer = new MemoryStream((int)groesse);
        var dateien = new List<SicherungsDatei>();
        var fehlend = new List<string>();
        using (var zip = new ZipArchive(puffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var strom = File.OpenRead(kopie))
                dateien.Add(Lege(zip, SicherungsFormat.DatenbankName, strom, CompressionLevel.Optimal));

            foreach (var foto in fotos)
            {
                var name = SicherungsFormat.FotoPraefix + foto.Dateiname;
                FileStream strom;
                try
                {
                    strom = File.OpenRead(foto.Pfad);
                }
                catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
                {
                    fehlend.Add(name);
                    warnungen.Add($"Ein Foto der Anlage «{foto.Anlage}» fehlt und ist nicht in der Sicherung: " +
                        foto.Dateiname);
                    continue;
                }

                using (strom)
                {
                    // JPEG und PNG sind schon komprimiert.
                    var gepackt = Lege(zip, name, strom, CompressionLevel.NoCompression);
                    dateien.Add(gepackt);
                    if (gepackt.Sha256 != foto.Sha256)
                        warnungen.Add($"Ein Foto der Anlage «{foto.Anlage}» wurde seit dem Import verändert " +
                            $"oder ist beschädigt: {foto.Dateiname}");
                }
            }

            SicherungsFormat.SchreibeInhalt(zip,
                new(SicherungsFormat.Version, jetzt, schema, anlagen, dateien, fehlend));
        }

        return puffer;
    }

    private static SicherungsDatei Lege(ZipArchive zip, string name, Stream quelle, CompressionLevel stufe)
    {
        using var pruefsumme = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var block = new byte[128 * 1024];
        long groesse = 0;
        using (var ziel = zip.CreateEntry(name, stufe).Open())
        {
            int gelesen;
            while ((gelesen = quelle.Read(block)) > 0)
            {
                pruefsumme.AppendData(block, 0, gelesen);
                ziel.Write(block, 0, gelesen);
                groesse += gelesen;
            }
        }
        return new(name, groesse, Convert.ToHexStringLower(pruefsumme.GetHashAndReset()));
    }

    private sealed record Eintrag(string Dateiname, string Pfad, string Sha256, string Anlage);

    private (int Schema, List<Eintrag> Fotos) LiesSchnappschuss(string kopie)
    {
        using var verbindung = OeffneNurLesend(kopie);
        var schema = Convert.ToInt32(Abfrage(verbindung, "PRAGMA user_version").ExecuteScalar());
        using var zeilen = Abfrage(verbindung,
            "SELECT f.dateiname, f.sha256, a.name FROM fotos f JOIN anlagen a ON a.id = f.anlage_id " +
            "ORDER BY f.rowid").ExecuteReader();
        var fotos = new List<Eintrag>();
        while (zeilen.Read())
        {
            var name = Path.GetFileName(zeilen.GetString(0));
            fotos.Add(new(name, Path.Combine(fotoOrdner, name), zeilen.GetString(1), zeilen.GetString(2)));
        }
        return (schema, fotos.DistinctBy(f => f.Dateiname).ToList());
    }

    // Liest die Datei so zurück, wie es das Wiederherstellen tun wird.
    private static void Pruefe(string datei, string passwort, string datenbank, int anlagen)
    {
        try
        {
            byte[] klar;
            using (var strom = File.OpenRead(datei))
                klar = SicherungsFormat.Entschluessle(strom, passwort);

            using var zip = new ZipArchive(new MemoryStream(klar), ZipArchiveMode.Read);
            var inhalt = SicherungsFormat.PruefeInhalt(zip);
            zip.GetEntry(SicherungsFormat.DatenbankName)!.ExtractToFile(datenbank);

            using var verbindung = OeffneNurLesend(datenbank);
            if (Abfrage(verbindung, "PRAGMA integrity_check").ExecuteScalar() as string != "ok")
                throw new SicherungsAbbruch("Die Datenbank in der Sicherung ist beschädigt.");
            var gezaehlt = Convert.ToInt32(Abfrage(verbindung, "SELECT count(*) FROM anlagen").ExecuteScalar());
            if (gezaehlt != anlagen || inhalt.Anlagen != anlagen)
                throw new SicherungsAbbruch("Die Anzahl der Anlagen in der Sicherung stimmt nicht.");
        }
        catch (Exception e) when (e is CryptographicException or InvalidDataException or SqliteException)
        {
            throw new SicherungsAbbruch(
                "Die geschriebene Datei liess sich nicht fehlerfrei zurücklesen. Bitte Datenträger prüfen.");
        }
    }

    // Zwei Sicherungen in derselben Sekunde: Die zweite bekommt die nächste freie.
    private static string Benenne(string vorlaeufig, string ordner, DateTime zeit)
    {
        for (var i = 0; ; i++)
        {
            var name = $"wra-{zeit.AddSeconds(i).ToString(Zeitmuster, CultureInfo.InvariantCulture)}.wrsicherung";
            var ziel = Path.Combine(ordner, name);
            if (Path.Exists(ziel))
                continue;
            File.Move(vorlaeufig, ziel, overwrite: false);
            return ziel;
        }
    }

    // Die eben erstellte Datei zählt mit und bleibt immer, auch wenn die Uhr des Laptops falsch geht.
    private static void RaeumeAuf(string ordner, string neu, List<string> warnungen)
    {
        try
        {
            var zuViel = Directory.EnumerateFiles(ordner)
                .Where(p => Path.GetFileName(p) != Path.GetFileName(neu) && IstEigene(Path.GetFileName(p)))
                // Gleiches Muster: Die Namen sortieren wie die Zeiten darin.
                .OrderByDescending(p => Path.GetFileName(p), StringComparer.Ordinal)
                .Skip(Behalten - 1)
                .ToList();
            foreach (var pfad in zuViel)
                File.Delete(pfad);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warnungen.Add($"Alte Sicherungen in «{ordner}» liessen sich nicht löschen.");
        }
    }

    private static bool IstEigene(string name) =>
        Namensmuster().Match(name) is { Success: true } treffer
        && DateTime.TryParseExact(treffer.Groups[1].Value, Zeitmuster, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _);

    [GeneratedRegex(@"\Awra-([0-9]{8}-[0-9]{6})\.wrsicherung\z")]
    private static partial Regex Namensmuster();

    private void Merke(string ordner, DateTimeOffset zeit, List<string> warnungen)
    {
        try
        {
            var einstellungen = new Einstellungen(db);
            einstellungen.Setze(SchluesselZielordner, ordner);
            einstellungen.Setze(SchluesselLetzteSicherung, zeit.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (SqliteException)
        {
            // Die Sicherung selbst ist gelungen und geprüft.
            warnungen.Add("Die Sicherung ist erstellt, ihr Zeitpunkt liess sich aber nicht speichern.");
        }
    }

    private static SqliteConnection OeffneNurLesend(string pfad)
    {
        var verbindung = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = pfad,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        verbindung.Open();
        return verbindung;
    }

    private static SqliteCommand Abfrage(SqliteConnection verbindung, string sql)
    {
        var befehl = verbindung.CreateCommand();
        befehl.CommandText = sql;
        return befehl;
    }

    // Ein Rest beim Aufräumen darf weder den Erfolg noch den eigentlichen Fehler verdecken.
    private static void LoescheWennMoeglich(Action loesche)
    {
        try
        {
            loesche();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private const string ZuGross =
        "Die Daten sind zu gross für eine Sicherung (höchstens rund 2 GB, vor allem Fotos zählen).";

    private static string Grund(Exception e) => e switch
    {
        SicherungsAbbruch => e.Message,
        OutOfMemoryException => "Die Daten sind zu gross für den freien Arbeitsspeicher. " +
            "Bitte andere Programme schliessen.",
        UnauthorizedAccessException => "Keine Berechtigung zum Lesen oder Schreiben.",
        // Windows: ERROR_DISK_FULL und ERROR_HANDLE_DISK_FULL; Linux: ENOSPC.
        IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) or 28 } =>
            "Auf dem Datenträger ist nicht genug Platz.",
        // Windows: ERROR_SHARING_VIOLATION und ERROR_LOCK_VIOLATION.
        IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) } =>
            "Eine Datei ist von einem anderen Programm gesperrt.",
        IOException => "Lesen oder Schreiben ist fehlgeschlagen.",
        SqliteException => "Die Datenbank liess sich nicht kopieren.",
        _ => $"Unerwarteter Fehler ({e.GetType().Name}).",
    };

    /// <summary>Ein Grund, dessen Meldung schon für die Anzeige formuliert ist.</summary>
    private sealed class SicherungsAbbruch(string meldung) : Exception(meldung);
}
