using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <param name="Zeit">Wann es in die App kam. null bei Fotos aus Versionen, die das noch nicht notierten.</param>
public record Foto(Guid Id, Guid AnlageId, string SchrittId, string Dateiname, string Sha256,
    DateTimeOffset? Zeit = null);

/// <summary>Das Foto lässt sich nicht übernehmen oder löschen. Die Meldung ist für die Anzeige gedacht.</summary>
public class FotoFehler(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>Fotos zu den Schritten einer Anlage. Die Dateien liegen im Ordner «fotos» neben der Datenbank.</summary>
public class FotoSpeicher(Datenbank db, TimeProvider? uhr = null)
{
    private const string Spalten = "id, anlage_id, schritt_id, dateiname, sha256, zeit";

    private readonly string _ordner = Path.Combine(Path.GetDirectoryName(db.Pfad)!, "fotos");

    /// <summary>Nur für Tests: läuft, wenn die Datei liegt und der Eintrag noch fehlt.</summary>
    internal Action<string>? VorDemEintrag { get; set; }

    /// <summary>Kopiert das Foto ohne Standort und andere Metadaten. Das Original bleibt, wie es ist.</summary>
    public Foto Importiere(Guid anlageId, string schrittId, string quellpfad)
    {
        var (daten, endung) = Bildbereinigung.Bereinige(LiesQuelle(quellpfad));
        var id = Guid.NewGuid();
        var foto = new Foto(id, anlageId, schrittId, id.ToString("N") + endung,
            Convert.ToHexStringLower(SHA256.HashData(daten)), (uhr ?? TimeProvider.System).GetLocalNow());

        // Zuerst die Datei, dann der Eintrag: Kein Eintrag zeigt je auf eine halbe oder fehlende Datei.
        Schreibe(Pfad(foto), daten);
        try
        {
            VorDemEintrag?.Invoke(Pfad(foto));
            db.Transaktion(t => t.Fuehre(
                    $"INSERT INTO fotos ({Spalten}) VALUES ($id, $anlage, $schritt, $name, $sha256, $zeit)",
                    ("$id", Text(foto.Id)), ("$anlage", Text(anlageId)), ("$schritt", schrittId),
                    ("$name", foto.Dateiname), ("$sha256", foto.Sha256),
                    ("$zeit", foto.Zeit!.Value.ToString("O", CultureInfo.InvariantCulture))));
        }
        catch (Exception e)
        {
            Sicherung.LoescheWennMoeglich(() => File.Delete(Pfad(foto)));
            const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
            if (e is SqliteException { SqliteExtendedErrorCode: Fremdschluessel })
                throw new AnlageUnbekannt($"Die Anlage {anlageId} gibt es nicht. Es wurde nichts gespeichert.", e);
            if (e is SqliteException)
                throw new FotoFehler("Das Foto liess sich nicht in die Datenbank eintragen. " +
                    "Es wurde nichts gespeichert.", e);
            throw;
        }

        return foto;
    }

    /// <summary>In der Reihenfolge, in der sie importiert wurden.</summary>
    public IReadOnlyList<Foto> Fotos(Guid anlageId) => db.Transaktion(t => t.Lies(
        z => new Foto(Guid.Parse(z.GetString(0)), Guid.Parse(z.GetString(1)), z.GetString(2), z.GetString(3),
            z.GetString(4), z.IsDBNull(5) ? null : DateTimeOffset.ParseExact(z.GetString(5), "O",
                CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)),
        $"SELECT {Spalten} FROM fotos WHERE anlage_id = $anlage ORDER BY rowid", ("$anlage", Text(anlageId))));

    /// <summary>Voller Pfad der Bilddatei, für Anzeige und PDF.</summary>
    public string Pfad(Foto foto) => Datei(foto.Dateiname);

    /// <summary>Öffnet eine Bilddatei zum Lesen. Löschen geht trotzdem, sonst bliebe sie unter Windows liegen.</summary>
    public static FileStream Oeffne(string pfad) =>
        new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    public void Loesche(Guid fotoId) => LoescheWo("id", fotoId);

    public void LoescheAlle(Guid anlageId) => LoescheWo("anlage_id", anlageId);

    // Zuerst die Einträge, dann die Dateien: Ein Abbruch hinterlässt höchstens eine Datei ohne Eintrag.
    private void LoescheWo(string spalte, Guid id)
    {
        LoescheDateien(db.Transaktion(t => t.Lies(z => z.GetString(0),
            $"DELETE FROM fotos WHERE {spalte} = $id RETURNING dateiname", ("$id", Text(id)))));
    }

    /// <summary>Löscht Bilddateien, deren Einträge schon weg sind.</summary>
    /// <exception cref="FotoFehler">Eine Datei liess sich nicht löschen. Die anderen sind weg.</exception>
    public void LoescheDateien(IEnumerable<string> namen)
    {
        var geblieben = new List<string>();
        Exception? ursache = null;
        foreach (var pfad in namen.Select(Datei))
        {
            try
            {
                File.Delete(pfad);
            }
            catch (DirectoryNotFoundException)
            {
                // Fehlt der Ordner, fehlt auch die Datei.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                geblieben.Add(pfad);
                ursache = e;
            }
        }

        if (geblieben.Count > 0)
            throw new FotoFehler(
                "Der Eintrag ist gelöscht, aber diese Dateien liessen sich nicht löschen. Bitte von Hand " +
                "entfernen: " + string.Join(", ", geblieben), ursache);
    }

    // Nur der Name zählt, auch wenn in einer fremden Datenbank ein Pfad stünde.
    private string Datei(string dateiname) => Path.Combine(_ordner, Path.GetFileName(dateiname));

    private static string Text(Guid id) => id.ToString("D");

    private static byte[] LiesQuelle(string pfad)
    {
        try
        {
            return File.ReadAllBytes(pfad);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new FotoFehler($"Die Datei «{pfad}» lässt sich nicht lesen.", e);
        }
    }

    // Unter vorläufigem Namen schreiben, auf den Datenträger bringen, dann umbenennen.
    private void Schreibe(string ziel, byte[] daten)
    {
        var vorlaeufig = ziel + ".tmp";
        try
        {
            Directory.CreateDirectory(_ordner);
            try
            {
                using (var strom = new FileStream(vorlaeufig, FileMode.CreateNew, FileAccess.Write))
                {
                    strom.Write(daten);
                    strom.Flush(flushToDisk: true);
                }
                File.Move(vorlaeufig, ziel);
            }
            catch
            {
                Sicherung.LoescheWennMoeglich(() => File.Delete(vorlaeufig));
                throw;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new FotoFehler($"Das Foto lässt sich nicht im Ordner «{_ordner}» speichern.", e);
        }
    }
}
