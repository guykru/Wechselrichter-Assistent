using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Eine abgeschlossene Jahreskontrolle.</summary>
/// <param name="Stand">Was die App dabei vom Gerät gelesen hat, als JSON. Den Inhalt kennt nur die App.</param>
public record Kontrolle(Guid Id, Guid AnlageId, DateTimeOffset Zeit, string Stand);

/// <summary>Merkt den Gerätestand jeder Kontrolle, damit die nächste zeigen kann, was sich geändert hat.</summary>
public class KontrollSpeicher(Datenbank db)
{
    /// <summary>Eine zweite Kontrolle am selben Tag ersetzt die erste, wie beim Bericht im Verlauf.</summary>
    public void Merke(Kontrolle k)
    {
        const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
        try
        {
            db.Loesche(t =>
            {
                foreach (var (id, zeit) in Lies(t, k.AnlageId))
                {
                    if (zeit.Date == k.Zeit.Date)
                        t.Fuehre("DELETE FROM kontrollen WHERE id = $id", ("$id", id));
                }

                t.Fuehre("INSERT INTO kontrollen (id, anlage_id, zeit, stand) VALUES ($id, $anlage, $zeit, $stand)",
                    ("$id", k.Id.ToString("D")), ("$anlage", k.AnlageId.ToString("D")),
                    ("$zeit", k.Zeit.ToString("O", CultureInfo.InvariantCulture)), ("$stand", k.Stand));
                return true;
            });
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }
    }

    /// <summary>Null, wenn die Anlage noch nie kontrolliert wurde.</summary>
    public Kontrolle? Letzte(Guid anlageId) => db.Transaktion(t =>
    {
        // Sortiert wird hier: Als Text verglichen, stünden Zeiten mit verschiedenem Offset falsch.
        var letzte = Lies(t, anlageId).OrderByDescending(k => k.Zeit).FirstOrDefault();
        return letzte.Id is null ? null : new Kontrolle(Guid.Parse(letzte.Id), anlageId, letzte.Zeit,
            (string)t.Wert("SELECT stand FROM kontrollen WHERE id = $id", ("$id", letzte.Id))!);
    });

    private static List<(string Id, DateTimeOffset Zeit)> Lies(SqliteTransaction t, Guid anlageId) => t.Lies(
        z => (z.GetString(0), DateTimeOffset.ParseExact(z.GetString(1), "O", CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind)),
        "SELECT id, zeit FROM kontrollen WHERE anlage_id = $anlage", ("$anlage", anlageId.ToString("D")));
}
