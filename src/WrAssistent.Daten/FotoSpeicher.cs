using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

public record Foto(Guid Id, Guid AnlageId, string SchrittId, string Dateiname, string Sha256);

/// <summary>Das Foto lässt sich nicht übernehmen oder löschen. Die Meldung ist für die Anzeige gedacht.</summary>
public class FotoFehler(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>Fotos zu den Schritten einer Anlage. Die Dateien liegen im Ordner «fotos» neben der Datenbank.</summary>
public class FotoSpeicher(Datenbank db)
{
    private const string Spalten = "id, anlage_id, schritt_id, dateiname, sha256";

    private readonly string _ordner = Path.Combine(Path.GetDirectoryName(db.Pfad)!, "fotos");

    /// <summary>Kopiert das Foto ohne Standort und andere Metadaten. Das Original bleibt, wie es ist.</summary>
    public Foto Importiere(Guid anlageId, string schrittId, string quellpfad)
    {
        var (daten, endung) = Bildbereinigung.Bereinige(LiesQuelle(quellpfad));
        var id = Guid.NewGuid();
        var foto = new Foto(id, anlageId, schrittId, id.ToString("N") + endung,
            Convert.ToHexStringLower(SHA256.HashData(daten)));

        // Zuerst die Datei, dann der Eintrag: Kein Eintrag zeigt je auf eine halbe oder fehlende Datei.
        Schreibe(Pfad(foto), daten);
        try
        {
            db.Transaktion(t => t.Befehl(
                    $"INSERT INTO fotos ({Spalten}) VALUES ($id, $anlage, $schritt, $name, $sha256)",
                    ("$id", Text(foto.Id)), ("$anlage", Text(anlageId)), ("$schritt", schrittId),
                    ("$name", foto.Dateiname), ("$sha256", foto.Sha256))
                .ExecuteNonQuery());
        }
        catch (Exception e)
        {
            File.Delete(Pfad(foto));
            const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
            if (e is SqliteException { SqliteExtendedErrorCode: Fremdschluessel })
                throw new AnlageUnbekannt($"Die Anlage {anlageId} gibt es nicht. Es wurde nichts gespeichert.", e);
            throw;
        }

        return foto;
    }

    /// <summary>In der Reihenfolge, in der sie importiert wurden.</summary>
    public IReadOnlyList<Foto> Fotos(Guid anlageId) => db.Transaktion(t =>
    {
        using var zeilen = t.Befehl($"SELECT {Spalten} FROM fotos WHERE anlage_id = $anlage ORDER BY rowid",
            ("$anlage", Text(anlageId))).ExecuteReader();
        var fotos = new List<Foto>();
        while (zeilen.Read())
            fotos.Add(new Foto(Guid.Parse(zeilen.GetString(0)), Guid.Parse(zeilen.GetString(1)),
                zeilen.GetString(2), zeilen.GetString(3), zeilen.GetString(4)));
        return fotos;
    });

    /// <summary>Voller Pfad der Bilddatei, für Anzeige und PDF.</summary>
    public string Pfad(Foto foto) => Datei(foto.Dateiname);

    public void Loesche(Guid fotoId) => LoescheWo("id", fotoId);

    public void LoescheAlle(Guid anlageId) => LoescheWo("anlage_id", anlageId);

    // Zuerst die Einträge, dann die Dateien: Ein Abbruch hinterlässt höchstens eine Datei ohne Eintrag.
    private void LoescheWo(string spalte, Guid id)
    {
        var namen = db.Transaktion(t =>
        {
            using var zeilen = t.Befehl($"DELETE FROM fotos WHERE {spalte} = $id RETURNING dateiname",
                ("$id", Text(id))).ExecuteReader();
            var liste = new List<string>();
            while (zeilen.Read())
                liste.Add(zeilen.GetString(0));
            return liste;
        });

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
                File.Delete(vorlaeufig);
                throw;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new FotoFehler($"Das Foto lässt sich nicht im Ordner «{_ordner}» speichern.", e);
        }
    }
}
