using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Pflicht ist nur der Name, alles andere darf leer sein.</summary>
public record Kunde(Guid Id, string Name, string Adresse, string Telefon, string Email, string Notiz)
{
    /// <summary>Unterscheidet Kunden mit gleichem Namen: die Adresse, sonst Telefon oder E-Mail.</summary>
    public string Zusatz => new[] { Adresse, Telefon, Email }.FirstOrDefault(t => t.Length > 0) ?? "";
}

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

    public void Speichere(Kunde k) => db.Transaktion(t => Schreibe(t, k));

    /// <summary>Speichert eine neue Anlage bei ihrem Kunden, alles oder nichts.</summary>
    /// <param name="neuer">Ein neuer Kunde, sonst muss es <paramref name="kundeId"/> schon geben.</param>
    public void LegeAn(Anlage anlage, Kunde? neuer, Guid kundeId) =>
        db.Transaktion(t => LegeAn(t, anlage, neuer, kundeId));

    internal static bool LegeAn(SqliteTransaction t, Anlage anlage, Kunde? neuer, Guid kundeId)
    {
        if (neuer is not null)
            Schreibe(t, neuer);
        AnlagenSpeicher.Schreibe(t, anlage);
        return OrdneZu(t, anlage.Id, kundeId);
    }

    // Kein REPLACE INTO: Das würde den Kunden löschen und damit seine Anlagen mitreissen.
    private static int Schreibe(SqliteTransaction t, Kunde k)
    {
        if (string.IsNullOrWhiteSpace(k.Name))
            throw new ArgumentException("Ein Kunde braucht einen Namen.", nameof(k));
        return t.Fuehre(
            """
            INSERT INTO kunden (id, name, adresse, telefon, email, notiz)
            VALUES ($id, $name, $adresse, $telefon, $email, $notiz)
            ON CONFLICT (id) DO UPDATE SET
                name = excluded.name, adresse = excluded.adresse, telefon = excluded.telefon,
                email = excluded.email, notiz = excluded.notiz
            """,
            ("$id", Text(k.Id)), ("$name", k.Name), ("$adresse", k.Adresse), ("$telefon", k.Telefon),
            ("$email", k.Email), ("$notiz", k.Notiz));
    }

    /// <summary>Löscht auch seine Anlagen und den Verlauf.</summary>
    /// <returns>Die gelöschten Anlagen, und die Dateinamen ihrer Fotos für
    /// <see cref="FotoSpeicher.LoescheDateien"/>.</returns>
    public (IReadOnlyList<Guid> Anlagen, IReadOnlyList<string> Fotos) Loesche(Guid id) => db.Loesche(t =>
    {
        var anlagen = t.Lies(z => Guid.Parse(z.GetString(0)), "SELECT id FROM anlagen WHERE kunde_id = $id",
            ("$id", Text(id)));
        var fotos = t.Lies(z => z.GetString(0),
            "SELECT f.dateiname FROM fotos f JOIN anlagen a ON a.id = f.anlage_id WHERE a.kunde_id = $id",
            ("$id", Text(id)));
        t.Fuehre("DELETE FROM kunden WHERE id = $id", ("$id", Text(id)));
        return ((IReadOnlyList<Guid>)anlagen, (IReadOnlyList<string>)fotos);
    });

    /// <summary>Anlage und ihr Kunde. Anlagen ohne Kunde fehlen.</summary>
    public IReadOnlyDictionary<Guid, Guid> Zuordnung() => db.Transaktion(t => t.Lies(
            z => (Anlage: Guid.Parse(z.GetString(0)), Kunde: Guid.Parse(z.GetString(1))),
            "SELECT id, kunde_id FROM anlagen WHERE kunde_id IS NOT NULL"))
        .ToDictionary(z => z.Anlage, z => z.Kunde);

    /// <exception cref="AnlageUnbekannt"/>
    /// <exception cref="KundeUnbekannt"/>
    /// <param name="neuer">Ein neuer Kunde, der dabei entsteht, alles oder nichts.</param>
    public void OrdneZu(Guid anlageId, Guid kundeId, Kunde? neuer = null) => db.Transaktion(t =>
    {
        if (neuer is not null)
            Schreibe(t, neuer);
        return OrdneZu(t, anlageId, kundeId);
    });

    private static bool OrdneZu(SqliteTransaction t, Guid anlageId, Guid kundeId)
    {
        if (t.Wert("SELECT 1 FROM kunden WHERE id = $id", ("$id", Text(kundeId))) is null)
            throw new KundeUnbekannt("Diesen Kunden gibt es nicht mehr. Es wurde nichts gespeichert.");
        if (t.Fuehre("UPDATE anlagen SET kunde_id = $kunde WHERE id = $id",
                ("$kunde", Text(kundeId)), ("$id", Text(anlageId))) == 0)
            throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr. Es wurde nichts gespeichert.");
        return true;
    }

    private static string Text(Guid id) => id.ToString("D");
}
