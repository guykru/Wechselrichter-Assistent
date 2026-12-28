using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Woran der Installateur bei einem Kunden wieder denken will, etwa eine Kontrolle.</summary>
/// <param name="Faellig">Der Tag, ab dem die App daran erinnert.</param>
/// <param name="Erledigt">Null, solange die Erinnerung offen ist.</param>
public record Erinnerung(Guid Id, Guid KundeId, DateOnly Faellig, string Text, DateTimeOffset? Erledigt);

/// <summary>Erinnerungen zu Kunden. Sie verschwinden mit dem Kunden.</summary>
public class ErinnerungSpeicher(Datenbank db)
{
    private const string Tag = "yyyy-MM-dd";
    private const string Auswahl = "SELECT id, kunde_id, faellig, text, erledigt FROM erinnerungen";

    public IReadOnlyList<Erinnerung> Alle() => Lies("");

    /// <summary>Alle offenen, die älteste zuerst.</summary>
    public IReadOnlyList<Erinnerung> Offene() => Lies(" WHERE erledigt IS NULL");

    /// <summary>Offene und erledigte eines Kunden, die älteste zuerst.</summary>
    public IReadOnlyList<Erinnerung> Kunde(Guid kundeId) => Lies(" WHERE kunde_id = $kunde", ("$kunde", Text(kundeId)));

    public Erinnerung Merke(Guid kundeId, DateOnly faellig, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Eine Erinnerung braucht einen Text.", nameof(text));
        const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
        var neu = new Erinnerung(Guid.NewGuid(), kundeId, faellig, text.Trim(), null);
        try
        {
            db.Transaktion(t => t.Fuehre(
                "INSERT INTO erinnerungen (id, kunde_id, faellig, text) VALUES ($id, $kunde, $faellig, $text)",
                ("$id", Text(neu.Id)), ("$kunde", Text(kundeId)),
                ("$faellig", faellig.ToString(Tag, CultureInfo.InvariantCulture)), ("$text", neu.Text)));
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new KundeUnbekannt("Diesen Kunden gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }

        return neu;
    }

    /// <summary>Eine schon erledigte Erinnerung behält ihre Zeit.</summary>
    public void Erledige(Guid id, DateTimeOffset zeit) => db.Transaktion(t => t.Fuehre(
        "UPDATE erinnerungen SET erledigt = $zeit WHERE id = $id AND erledigt IS NULL",
        ("$id", Text(id)), ("$zeit", zeit.ToString("O", CultureInfo.InvariantCulture))));

    public void Loesche(Guid id) =>
        db.Loesche(t => t.Fuehre("DELETE FROM erinnerungen WHERE id = $id", ("$id", Text(id))));

    private List<Erinnerung> Lies(string wo, params (string, object?)[] werte) => db.Transaktion(t => t.Lies(
            z => new Erinnerung(Guid.Parse(z.GetString(0)), Guid.Parse(z.GetString(1)),
                DateOnly.ParseExact(z.GetString(2), Tag, CultureInfo.InvariantCulture), z.GetString(3),
                z.IsDBNull(4) ? null : DateTimeOffset.ParseExact(z.GetString(4), "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind)),
            Auswahl + wo + " ORDER BY rowid", werte))
        .OrderBy(e => e.Faellig)
        .ToList();

    private static string Text(Guid id) => id.ToString("D");
}
