using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace WrAssistent.Daten;

/// <summary>Was in einer Sicherung steckt, zur Anzeige vor dem Wiederherstellen.</summary>
public record SicherungsInhalt(DateTimeOffset Zeit, int Anlagen, int SchemaVersion);

/// <summary>Das Passwort stimmt nicht, oder die Datei ist beschädigt oder keine Sicherung dieser App. Falsches
/// Passwort und veränderte Datei lassen sich nicht unterscheiden.</summary>
public class PasswortFalschOderBeschaedigt(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>Die Sicherung stammt von einer neueren Version der App.</summary>
public class SicherungZuNeu(string meldung) : Exception(meldung);

/// <summary>Das Wiederherstellen geht nicht, aus einem anderen Grund als der Sicherung selbst. Die Meldung ist
/// für die Anzeige gedacht.</summary>
public class WiederherstellungFehler(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>Holt Datenbank und Fotos aus einer Sicherung zurück, ohne die aktuellen Daten je zu verlieren.</summary>
public partial class Wiederherstellung(TimeProvider uhr)
{
    /// <summary>Ordner im Datenordner mit den letzten Ständen vor einer Wiederherstellung.</summary>
    internal const string VorherName = "vor-wiederherstellung";

    private const string SperreName = "wiederherstellung.sperre";
    private const string Zeitmuster = "yyyy-MM-dd_HHmmss";
    private const int Behalten = 3;
    private const long Reserve = 50 * 1024 * 1024;

    /// <summary>Nur für Tests: wird nach jedem Schritt aufgerufen, der den Datenordner verändert.</summary>
    internal Action<string>? Haltepunkt { get; set; }

    internal Func<string, long> FreierPlatz { get; set; } = ordner => new DriveInfo(ordner).AvailableFreeSpace;

    /// <summary>Prüft die Sicherung vollständig, nur im Arbeitsspeicher: Nichts Entschlüsseltes kommt auf den
    /// Datenträger.</summary>
    /// <exception cref="PasswortFalschOderBeschaedigt"/>
    /// <exception cref="SicherungZuNeu"/>
    /// <exception cref="WiederherstellungFehler">Die Datei lässt sich nicht lesen.</exception>
    public SicherungsInhalt Pruefe(string datei, string passwort)
    {
        using var zip = LiesGeprueft(datei, passwort, out var inhalt);
        return new(inhalt.Zeit, inhalt.Anlagen, inhalt.SchemaVersion);
    }

    /// <summary>
    /// Ersetzt Datenbank und Fotos im Datenordner. Der Aufrufer muss die Datenbank vorher schliessen
    /// (<see cref="Datenbank.Dispose"/>) und danach neu öffnen. Bei jeder Ausnahme gelten die bisherigen Daten.
    /// </summary>
    /// <exception cref="PasswortFalschOderBeschaedigt"/>
    /// <exception cref="SicherungZuNeu"/>
    /// <exception cref="WiederherstellungFehler">Etwa wenn Dateien in Gebrauch sind oder der Platz fehlt.</exception>
    public void StelleWiederHer(string datei, string passwort, string datenordner)
    {
        var ordner = Path.GetFullPath(datenordner);
        using var zip = LiesGeprueft(datei, passwort, out var inhalt);
        try
        {
            Directory.CreateDirectory(ordner);
            using var sperre = Sperre(ordner);
            var tausch = new Datentausch(ordner, Haltepunkt);
            tausch.SetzeFort(); // Reste eines früheren Laufs
            try
            {
                Ersetze(zip, inhalt, ordner, tausch);
            }
            finally
            {
                tausch.RaeumeAuf();
            }
        }
        catch (Exception e) when (e is not WiederherstellungFehler)
        {
            throw new WiederherstellungFehler(
                $"Das Wiederherstellen ist fehlgeschlagen: {Sicherung.Grund(e)} Die bisherigen Daten gelten weiter.", e);
        }
    }

    /// <summary>
    /// Beim Start der App aufzurufen, bevor die Datenbank geöffnet wird. Hat ein Stromausfall eine
    /// Wiederherstellung unterbrochen, gilt danach der ganze alte oder der ganze neue Stand.
    /// </summary>
    /// <exception cref="WiederherstellungFehler">Der Tausch lässt sich noch nicht beenden. Nichts ist verloren,
    /// ein neuer Start versucht es wieder.</exception>
    public static void SetzeFort(string datenordner) => SetzeFort(datenordner, null);

    internal static void SetzeFort(string datenordner, Action<string>? haltepunkt)
    {
        var ordner = Path.GetFullPath(datenordner);
        if (!Datentausch.IstUnterbrochen(ordner) && !Directory.Exists(Path.Combine(ordner, Datentausch.ArbeitName)))
            return;
        try
        {
            using var sperre = Sperre(ordner);
            new Datentausch(ordner, haltepunkt).SetzeFort();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new WiederherstellungFehler("Eine unterbrochene Wiederherstellung liess sich nicht abschliessen: " +
                $"{Sicherung.Grund(e)} Die Daten sind noch da. Bitte die App neu starten.", e);
        }
    }

    // Damit eine zweite gestartete App nicht mitten im Lauf aufräumt.
    private static FileStream Sperre(string ordner)
    {
        try
        {
            return new FileStream(Path.Combine(ordner, SperreName), FileMode.OpenOrCreate, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException e)
        {
            throw new WiederherstellungFehler(
                "Im Datenordner lässt sich nicht arbeiten. Läuft die App noch einmal und stellt gerade wieder her?", e);
        }
    }

    // ---- Sicherung lesen und prüfen ----

    private static ZipArchive LiesGeprueft(string datei, string passwort, out SicherungsManifest inhalt)
    {
        try
        {
            byte[] klar;
            using (var strom = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.Read))
                klar = SicherungsFormat.Entschluessle(strom, passwort);

            var zip = new ZipArchive(new MemoryStream(klar), ZipArchiveMode.Read);
            // Zuerst die Version: In einer neueren Sicherung darf auch anderes liegen.
            inhalt = SicherungsFormat.LiesInhalt(zip);
            if (inhalt.SchemaVersion > Datenbank.Migrationen.Count)
                throw new SicherungZuNeu($"Die Sicherung hat den Stand {inhalt.SchemaVersion}, diese App kennt nur " +
                    $"den Stand {Datenbank.Migrationen.Count}. Bitte die neuere Version der App verwenden.");
            SicherungsFormat.PruefeInhalt(zip);
            PruefeDatenbank(zip.GetEntry(SicherungsFormat.DatenbankName)!, inhalt);
            return zip;
        }
        catch (Exception e) when (e is CryptographicException or InvalidDataException or SqliteException)
        {
            throw new PasswortFalschOderBeschaedigt(
                "Die Sicherung lässt sich nicht lesen. Das Passwort ist falsch, oder die Datei ist beschädigt. " +
                "Die bisherigen Daten sind unverändert.", e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            throw new WiederherstellungFehler(e is FileNotFoundException or DirectoryNotFoundException
                ? $"Die Sicherung «{datei}» ist nicht da. Ist der Datenträger eingesteckt?"
                : $"Die Sicherung «{datei}» liess sich nicht öffnen: {Sicherung.Grund(e)}", e);
        }
    }

    // Aus dem Speicher statt über eine Datei: So kann keine entschlüsselte Kopie liegen bleiben.
    private static void PruefeDatenbank(ZipArchiveEntry eintrag, SicherungsManifest inhalt)
    {
        const int NurLesen = 4; // SQLITE_DESERIALIZE_READONLY
        var daten = new byte[eintrag.Length];
        using (var strom = eintrag.Open())
            strom.ReadExactly(daten);

        var fest = GCHandle.Alloc(daten, GCHandleType.Pinned);
        try
        {
            // Ohne Pool: Die Verbindung muss zu sein, bevor der Speicher freigegeben wird.
            using var verbindung = new SqliteConnection("Data Source=:memory:;Pooling=False");
            verbindung.Open();
            SqliteException.ThrowExceptionForRC(raw.sqlite3_deserialize(verbindung.Handle!, "main",
                fest.AddrOfPinnedObject(), daten.Length, daten.Length, NurLesen), verbindung.Handle!);

            if (!IstHeil(verbindung)
                || Zahl(verbindung, "PRAGMA user_version") != inhalt.SchemaVersion || inhalt.SchemaVersion < 1
                || Zahl(verbindung, "SELECT count(*) FROM anlagen") != inhalt.Anlagen)
                throw new InvalidDataException("Die Datenbank in der Sicherung ist beschädigt.");
        }
        finally
        {
            fest.Free();
        }
    }

    private static bool IstHeil(SqliteConnection verbindung) =>
        Sicherung.Abfrage(verbindung, "PRAGMA integrity_check").ExecuteScalar() as string == "ok";

    private static long Zahl(SqliteConnection verbindung, string sql) =>
        Convert.ToInt64(Sicherung.Abfrage(verbindung, sql).ExecuteScalar(), CultureInfo.InvariantCulture);

    // ---- Wiederherstellen ----

    private void Ersetze(ZipArchive zip, SicherungsManifest inhalt, string ordner, Datentausch tausch)
    {
        PruefeObFrei(ordner);
        PruefePlatz(zip, ordner);

        Directory.CreateDirectory(tausch.Arbeit);
        var vorher = SichereAktuellenStand(ordner, tausch.Arbeit, out var zielordner, out var letzteSicherung);
        Packe(zip, tausch.Neu);
        BereiteVor(Path.Combine(tausch.Neu, SicherungsFormat.DatenbankName), inhalt, zielordner, letzteSicherung);

        var abgelegt = vorher is null ? null : LegeAb(vorher, ordner);
        try
        {
            Haltepunkt?.Invoke("Stand abgelegt");
            tausch.Tausche();
        }
        catch
        {
            // Der alte Stand gilt wieder, die Kopie davon wäre nur doppelt. Ist der Tausch noch offen, bleibt sie.
            if (abgelegt is not null && !Datentausch.IstUnterbrochen(ordner))
                Sicherung.LoescheWennMoeglich(() => Directory.Delete(abgelegt, recursive: true));
            throw;
        }
        if (abgelegt is not null)
            RaeumeVorherigeAuf(abgelegt);
    }

    private static void PruefeObFrei(string ordner)
    {
        var datenbank = Path.Combine(ordner, SicherungsFormat.DatenbankName);
        // Zuerst über SQLite: Unter Linux gäbe das Öffnen und Schliessen der Datei dessen Sperren frei.
        if (File.Exists(datenbank) && new FileInfo(datenbank).Length > 0 && IstVonSqliteBelegt(datenbank))
            throw InGebrauch();

        var fotos = Path.Combine(ordner, Datentausch.FotoOrdnerName);
        var dateien = Datentausch.DatenbankDateien.Select(n => Path.Combine(ordner, n)).Where(File.Exists)
            .Concat(AlleDateien(fotos));
        try
        {
            foreach (var datei in dateien)
                Datentausch.Versuche(() => new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.None).Dispose());
        }
        catch (IOException e)
        {
            throw InGebrauch(e);
        }
    }

    private static WiederherstellungFehler InGebrauch(Exception? ursache = null) => new(
        "Die Daten sind noch in Gebrauch. Bitte andere Fenster der App und Programme schliessen, die Fotos " +
        "anzeigen, und nochmals versuchen. Es wurde nichts verändert.", ursache);

    private static bool IstVonSqliteBelegt(string datenbank)
    {
        const int Belegt = 5;
        const int Gesperrt = 6;
        const int KeinCheckpointBeimSchliessen = 1006; // SQLITE_DBCONFIG_NO_CKPT_ON_CLOSE
        try
        {
            using var verbindung = Verbinde(datenbank);
            // Ein WAL nach einem Absturz bleibt unberührt liegen, damit diese Prüfung nichts verändert.
            if (File.Exists(datenbank + "-wal"))
                raw.sqlite3_db_config(verbindung.Handle!, KeinCheckpointBeimSchliessen, 1, out _);
            // Auch eine offene Verbindung, die gerade nichts tut, verhindert die alleinige Sperre.
            Sicherung.Abfrage(verbindung, "PRAGMA locking_mode = EXCLUSIVE").ExecuteNonQuery();
            Zahl(verbindung, "SELECT count(*) FROM sqlite_master");
            return false;
        }
        catch (SqliteException e)
        {
            return e.SqliteErrorCode is Belegt or Gesperrt; // alles andere: beschädigt, aber frei
        }
    }

    private static SqliteConnection Verbinde(string pfad)
    {
        var verbindung = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = pfad,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            DefaultTimeout = 1, // Sekunden; so lange wird auf eine Sperre gewartet
        }.ToString());
        verbindung.Open();
        return verbindung;
    }

    private void PruefePlatz(ZipArchive zip, string ordner)
    {
        var neu = zip.Entries.Sum(e => e.Length);
        var neueDatenbank = zip.GetEntry(SicherungsFormat.DatenbankName)!.Length;
        var alteDatenbank = Datentausch.DatenbankDateien.Select(n => new FileInfo(Path.Combine(ordner, n)))
            .Where(d => d.Exists).Sum(d => d.Length);
        var alteFotos = AlleDateien(Path.Combine(ordner, Datentausch.FotoOrdnerName))
            .Sum(p => new FileInfo(p).Length);

        // Datenbanken mehrfach: Arbeitskopie, gesicherte Kopie und das WAL beim Anheben des Schemas.
        var noetig = neu + 2 * neueDatenbank + 3 * alteDatenbank + alteFotos + Reserve;
        if (FreierPlatz(ordner) < noetig)
            throw new WiederherstellungFehler("Auf dem Laptop ist zu wenig Platz. Nötig sind rund " +
                $"{(noetig + 999_999) / 1_000_000} MB. Es wurde nichts verändert.");
    }

    /// <summary>Legt den aktuellen Stand lesbar in den Arbeitsordner. null, wenn es noch keinen gibt.</summary>
    private string? SichereAktuellenStand(string ordner, string arbeit, out string? zielordner,
        out string? letzteSicherung)
    {
        zielordner = letzteSicherung = null;
        var dateien = Datentausch.DatenbankDateien.Where(n => File.Exists(Path.Combine(ordner, n))).ToList();
        var fotos = AlleDateien(Path.Combine(ordner, Datentausch.FotoOrdnerName))
            .Select(p => Path.GetRelativePath(ordner, p)).ToList();
        if (dateien.Count == 0 && fotos.Count == 0)
            return null;

        var vorher = Directory.CreateDirectory(Path.Combine(arbeit, "vorher")).FullName;
        if (dateien.Count > 0)
        {
            // Gelesen wird aus einer Kopie: SQLite würde beim Öffnen ein WAL in die Originale einarbeiten.
            var roh = Directory.CreateDirectory(Path.Combine(arbeit, "roh")).FullName;
            Kopiere(ordner, roh, dateien);
            if (!KopiereLesbar(roh, vorher, out zielordner, out letzteSicherung))
                Kopiere(ordner, vorher, dateien);
        }
        Kopiere(ordner, vorher, fotos);
        Haltepunkt?.Invoke("Stand kopiert");
        return vorher;
    }

    /// <summary>false, wenn die Datenbank beschädigt oder leer ist; dann liegt nichts Halbes am Ziel.</summary>
    private static bool KopiereLesbar(string von, string nach, out string? zielordner, out string? letzteSicherung)
    {
        zielordner = letzteSicherung = null;
        var quelle = Path.Combine(von, SicherungsFormat.DatenbankName);
        var ziel = Path.Combine(nach, SicherungsFormat.DatenbankName);
        // Eine leere Datei gälte für SQLite als heile Datenbank, und ein WAL daneben würde verworfen.
        if (!File.Exists(quelle) || new FileInfo(quelle).Length == 0)
            return false;
        try
        {
            using (var verbindung = Verbinde(quelle))
            {
                zielordner = LiesEinstellung(verbindung, Sicherung.SchluesselZielordner);
                letzteSicherung = LiesEinstellung(verbindung, Sicherung.SchluesselLetzteSicherung);
                File.WriteAllBytes(ziel, []);
                using var kopie = Verbinde(ziel);
                verbindung.BackupDatabase(kopie);
                Sicherung.Abfrage(kopie, "PRAGMA journal_mode = DELETE").ExecuteNonQuery();
                if (IstHeil(kopie))
                    return true;
            }
        }
        catch (SqliteException)
        {
        }
        foreach (var name in Datentausch.DatenbankDateien)
            File.Delete(Path.Combine(nach, name));
        return false;
    }

    private static string? LiesEinstellung(SqliteConnection verbindung, string schluessel)
    {
        try
        {
            using var befehl = Sicherung.Abfrage(verbindung,
                "SELECT wert FROM einstellungen WHERE schluessel = $schluessel");
            befehl.Parameters.AddWithValue("$schluessel", schluessel);
            return befehl.ExecuteScalar() as string;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    // Samt Unterordnern: Beim Tausch weicht der ganze Ordner, also muss auch alles darin gesichert sein.
    private static string[] AlleDateien(string ordner) =>
        Directory.Exists(ordner) ? Directory.GetFiles(ordner, "*", SearchOption.AllDirectories) : [];

    private static void Kopiere(string von, string nach, IEnumerable<string> namen)
    {
        foreach (var name in namen)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(nach, name))!);
            using var quelle = File.OpenRead(Path.Combine(von, name));
            Schreibe(quelle, Path.Combine(nach, name));
        }
    }

    // Bis auf den Datenträger: Beim Tausch müssen alle Inhalte schon sicher sein.
    private static void Schreibe(Stream quelle, string pfad)
    {
        using var ziel = new FileStream(pfad, FileMode.CreateNew, FileAccess.Write);
        quelle.CopyTo(ziel);
        ziel.Flush(flushToDisk: true);
    }

    private void Packe(ZipArchive zip, string neu)
    {
        Directory.CreateDirectory(Path.Combine(neu, Datentausch.FotoOrdnerName));
        foreach (var eintrag in zip.Entries.Where(e => e.FullName != SicherungsFormat.InhaltName))
        {
            // Die Namen hat PruefeInhalt schon auf «daten.db» und «fotos/<Name>» beschränkt.
            using var strom = eintrag.Open();
            Schreibe(strom, Path.Combine(neu, eintrag.FullName));
        }
        Haltepunkt?.Invoke("ausgepackt");
    }

    /// <summary>Hebt das Schema an und setzt, was zu diesem Rechner gehört und nicht zur Sicherung.</summary>
    private static void BereiteVor(string pfad, SicherungsManifest inhalt, string? zielordner, string? letzteSicherung)
    {
        using (var db = Datenbank.Oeffne(pfad))
        {
            var einstellungen = new Einstellungen(db);
            if (zielordner is not null)
                einstellungen.Setze(Sicherung.SchluesselZielordner, zielordner);
            if (letzteSicherung is not null)
                einstellungen.Setze(Sicherung.SchluesselLetzteSicherung, letzteSicherung);
            else
                db.Transaktion(t => t.Befehl("DELETE FROM einstellungen WHERE schluessel = $schluessel",
                    ("$schluessel", Sicherung.SchluesselLetzteSicherung)).ExecuteNonQuery());
        }

        // Mit Schreibrecht: Nur so räumt SQLite beim Schliessen das WAL wieder weg.
        using (var verbindung = Verbinde(pfad))
        {
            if (!IstHeil(verbindung) || Zahl(verbindung, "SELECT count(*) FROM anlagen") != inhalt.Anlagen)
                throw new WiederherstellungFehler(
                    "Die ausgepackte Datenbank ist nicht in Ordnung. Die bisherigen Daten gelten weiter.");
        }
        using var datei = new FileStream(pfad, FileMode.Open, FileAccess.ReadWrite);
        datei.Flush(flushToDisk: true);
    }

    // ---- Vorherige Stände ----

    private string LegeAb(string vorher, string ordner)
    {
        var sammlung = Directory.CreateDirectory(Path.Combine(ordner, VorherName)).FullName;
        var zeit = uhr.GetLocalNow().DateTime;
        string ziel;
        do
        {
            ziel = Path.Combine(sammlung, zeit.ToString(Zeitmuster, CultureInfo.InvariantCulture));
            zeit = zeit.AddSeconds(1);
        }
        while (Path.Exists(ziel));

        // Erst vollständig unter dem endgültigen Namen: Dort liegt nie etwas Halbes.
        Datentausch.Versuche(() => Directory.Move(vorher, ziel));
        return ziel;
    }

    // Der eben abgelegte Stand bleibt immer, auch wenn die Uhr des Laptops falsch geht.
    private static void RaeumeVorherigeAuf(string neu) => Sicherung.LoescheWennMoeglich(() =>
    {
        var zuViel = Directory.GetDirectories(Path.GetDirectoryName(neu)!)
            .Where(p => p != neu && Standmuster().IsMatch(Path.GetFileName(p)))
            .OrderByDescending(p => Path.GetFileName(p), StringComparer.Ordinal)
            .Skip(Behalten - 1);
        foreach (var pfad in zuViel)
            Directory.Delete(pfad, recursive: true);
    });

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{6}\z")]
    private static partial Regex Standmuster();
}
