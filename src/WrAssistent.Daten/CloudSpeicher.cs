using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Eine Anlage in einem Konto bei Deye Cloud oder Solarman.</summary>
/// <param name="Anbieter">«Deye» oder «Solarman».</param>
public readonly record struct Cloudnummer(string Anbieter, long Nummer);

/// <summary>Was mit einer Anlage aus der Cloud geschieht.</summary>
/// <param name="AnlageId">Die Anlage der App, zu der sie gehört.</param>
/// <param name="Neu">Null, wenn es die Anlage in der App schon gibt. Dann bleibt auch ihr Kunde.</param>
/// <param name="NeuerKunde">Ein Kunde, der dabei entsteht. Mehrere Anlagen dürfen denselben nennen.</param>
/// <param name="KundeId">Wem die neue Anlage gehört.</param>
public record Clouduebernahme(Cloudnummer Cloud, Guid AnlageId, Anlage? Neu = null, Kunde? NeuerKunde = null,
    Guid KundeId = default);

/// <summary>Merkt sich, welche Anlagen aus der Cloud schon in der App sind.</summary>
public class CloudSpeicher(Datenbank db)
{
    public IReadOnlyDictionary<Cloudnummer, Guid> Zuordnung() => db.Transaktion(t => t.Lies(
            z => (Cloud: new Cloudnummer(z.GetString(0), z.GetInt64(1)), Anlage: Guid.Parse(z.GetString(2))),
            "SELECT anbieter, nummer, anlage_id FROM cloud_anlagen"))
        .ToDictionary(z => z.Cloud, z => z.Anlage);

    /// <summary>Alles oder nichts.</summary>
    /// <exception cref="AnlageUnbekannt"/>
    /// <exception cref="KundeUnbekannt"/>
    public void Uebernimm(IReadOnlyList<Clouduebernahme> liste)
    {
        const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
        try
        {
            db.Transaktion(t =>
            {
                foreach (var u in liste)
                {
                    if (u.Neu is { } anlage)
                        KundenSpeicher.LegeAn(t, anlage, u.NeuerKunde, u.KundeId);
                    t.Fuehre(
                        "INSERT INTO cloud_anlagen (anbieter, nummer, anlage_id) VALUES ($anbieter, $nummer, $anlage) " +
                        "ON CONFLICT (anbieter, nummer) DO UPDATE SET anlage_id = excluded.anlage_id",
                        ("$anbieter", u.Cloud.Anbieter), ("$nummer", u.Cloud.Nummer), ("$anlage", u.AnlageId.ToString("D")));
                }

                return liste.Count;
            });
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt("Eine der Anlagen gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }
    }
}
