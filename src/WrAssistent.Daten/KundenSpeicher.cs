namespace WrAssistent.Daten;

/// <summary>Pflicht ist nur der Name, alles andere darf leer sein.</summary>
public record Kunde(Guid Id, string Name, string Adresse, string Telefon, string Email, string Notiz);

/// <summary>Zu dieser Id ist kein Kunde gespeichert, etwa weil er inzwischen gelöscht wurde.</summary>
public class KundeUnbekannt(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>Kunden und welche Anlage zu wem gehört. Die Zuordnung ist nicht Teil von «Anlage», so kann das
/// Speichern der Eckdaten sie nicht überschreiben.</summary>
public class KundenSpeicher(Datenbank db)
{
    public IReadOnlyList<Kunde> Alle() => db.Transaktion(t => t.Lies(
            z => new Kunde(Guid.Parse(z.GetString(0)), z.GetString(1), z.GetString(2), z.GetString(3), z.GetString(4),
                z.GetString(5)),
            "SELECT id, name, adresse, telefon, email, notiz FROM kunden"))
        .OrderBy(k => k.Name, StringComparer.CurrentCulture)
        .ToList();

    // Kein REPLACE INTO: Das würde den Kunden löschen und damit seine Anlagen mitreissen.
    public void Speichere(Kunde k)
    {
        if (string.IsNullOrWhiteSpace(k.Name))
            throw new ArgumentException("Ein Kunde braucht einen Namen.", nameof(k));
        db.Transaktion(t => t.Fuehre(
            """
            INSERT INTO kunden (id, name, adresse, telefon, email, notiz)
            VALUES ($id, $name, $adresse, $telefon, $email, $notiz)
            ON CONFLICT (id) DO UPDATE SET
                name = excluded.name, adresse = excluded.adresse, telefon = excluded.telefon,
                email = excluded.email, notiz = excluded.notiz
            """,
            ("$id", Text(k.Id)), ("$name", k.Name), ("$adresse", k.Adresse), ("$telefon", k.Telefon),
            ("$email", k.Email), ("$notiz", k.Notiz)));
    }

    /// <summary>Löscht auch seine Anlagen und den Verlauf. Die Fotodateien vorher über den
    /// <see cref="FotoSpeicher"/> löschen.</summary>
    public void Loesche(Guid id) =>
        db.Transaktion(t => t.Fuehre("DELETE FROM kunden WHERE id = $id", ("$id", Text(id))));

    /// <summary>Anlage und ihr Kunde. Anlagen ohne Kunde fehlen.</summary>
    public IReadOnlyDictionary<Guid, Guid> Zuordnung() => db.Transaktion(t => t.Lies(
            z => (Anlage: Guid.Parse(z.GetString(0)), Kunde: Guid.Parse(z.GetString(1))),
            "SELECT id, kunde_id FROM anlagen WHERE kunde_id IS NOT NULL"))
        .ToDictionary(z => z.Anlage, z => z.Kunde);

    /// <exception cref="AnlageUnbekannt"/>
    /// <exception cref="KundeUnbekannt"/>
    public void OrdneZu(Guid anlageId, Guid kundeId) => db.Transaktion(t =>
    {
        if (t.Wert("SELECT 1 FROM kunden WHERE id = $id", ("$id", Text(kundeId))) is null)
            throw new KundeUnbekannt("Diesen Kunden gibt es nicht mehr. Es wurde nichts gespeichert.");
        if (t.Fuehre("UPDATE anlagen SET kunde_id = $kunde WHERE id = $id",
                ("$kunde", Text(kundeId)), ("$id", Text(anlageId))) == 0)
            throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr. Es wurde nichts gespeichert.");
        return true;
    });

    private static string Text(Guid id) => id.ToString("D");
}
