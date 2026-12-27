using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

public enum Verlaufsart { Besuch, Einstellprotokoll, Pruefbericht, Kontrollbericht }

/// <summary>Gehört zu einer Anlage, oder ohne Anlage direkt zum Kunden. Genau eines von beiden ist gesetzt.</summary>
/// <param name="Dateiname">Name des PDF, leer bei einem Besuch.</param>
public record Verlaufseintrag(Guid Id, Guid? KundeId, Guid? AnlageId, Verlaufsart Art, DateTimeOffset Zeit,
    string Text, string Dateiname);

/// <summary>Besuche und gespeicherte Protokolle. Die PDF liegen in der Datenbank und damit in jeder Sicherung.</summary>
public class VerlaufSpeicher(Datenbank db)
{
    private const string Auswahl =
        "SELECT v.id, v.kunde_id, v.anlage_id, v.art, v.zeit, v.text, v.dateiname FROM verlauf v";

    /// <summary>Alle Einträge ohne die PDF, das Neuste zuerst.</summary>
    public IReadOnlyList<Verlaufseintrag> Alle() => Lies("");

    /// <summary>Was zum Kunden oder zu einer seiner Anlagen gehört, das Neuste zuerst.</summary>
    public IReadOnlyList<Verlaufseintrag> Kunde(Guid kundeId) => Lies(
        " LEFT JOIN anlagen a ON a.id = v.anlage_id WHERE v.kunde_id = $kunde OR a.kunde_id = $kunde",
        ("$kunde", Text(kundeId)));

    /// <param name="anlageId">null: Der Besuch gilt dem Kunden und keiner bestimmten Anlage.</param>
    public void NotiereBesuch(Guid kundeId, Guid? anlageId, DateTimeOffset zeit, string text) => Speichere(t =>
        Schreibe(t, new Verlaufseintrag(Guid.NewGuid(), anlageId is null ? kundeId : null, anlageId,
            Verlaufsart.Besuch, zeit, text, ""), null));

    /// <summary>Ein zweites Protokoll gleicher Art am selben Tag ersetzt das erste: Es war eine Korrektur.</summary>
    public void SpeichereProtokoll(Verlaufseintrag e, byte[] pdf) => Speichere(t =>
    {
        foreach (var (id, zeit) in t.Lies(z => (z.GetString(0), Zeit(z.GetString(1))),
                     "SELECT id, zeit FROM verlauf WHERE anlage_id = $anlage AND art = $art",
                     ("$anlage", Text(e.AnlageId)), ("$art", e.Art.ToString())))
        {
            if (zeit.Date == e.Zeit.Date)
                t.Fuehre("DELETE FROM verlauf WHERE id = $id", ("$id", id));
        }
        Schreibe(t, e, pdf);
    });

    /// <summary>null, wenn es den Eintrag nicht gibt oder kein PDF dazu.</summary>
    public byte[]? Pdf(Guid id) => db.Transaktion(t =>
        t.Wert("SELECT pdf FROM verlauf WHERE id = $id", ("$id", Text(id)))) as byte[];

    public void Loesche(Guid id) =>
        db.Loesche(t => t.Fuehre("DELETE FROM verlauf WHERE id = $id", ("$id", Text(id))));

    private void Speichere(Action<SqliteTransaction> arbeit)
    {
        const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
        try
        {
            // Ein neues Protokoll ersetzt oft ein altes.
            db.Loesche(t =>
            {
                arbeit(t);
                return true;
            });
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt("Diese Anlage oder diesen Kunden gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }
    }

    private static void Schreibe(SqliteTransaction t, Verlaufseintrag e, byte[]? pdf) => t.Fuehre(
        "INSERT INTO verlauf (id, kunde_id, anlage_id, art, zeit, text, dateiname, pdf) " +
        "VALUES ($id, $kunde, $anlage, $art, $zeit, $text, $name, $pdf)",
        ("$id", Text(e.Id)), ("$kunde", Text(e.KundeId)), ("$anlage", Text(e.AnlageId)), ("$art", e.Art.ToString()),
        ("$zeit", e.Zeit.ToString("O", CultureInfo.InvariantCulture)), ("$text", e.Text), ("$name", e.Dateiname),
        ("$pdf", pdf));

    // Sortiert wird hier: Als Text verglichen, stünden Zeiten mit verschiedenem Offset falsch.
    private List<Verlaufseintrag> Lies(string wo, params (string, object?)[] werte) => db.Transaktion(t => t.Lies(
            z => new Verlaufseintrag(Guid.Parse(z.GetString(0)), Id(z, 1), Id(z, 2),
                Enum.Parse<Verlaufsart>(z.GetString(3)), Zeit(z.GetString(4)), z.GetString(5), z.GetString(6)),
            Auswahl + wo + " ORDER BY v.rowid DESC", werte))
        .OrderByDescending(e => e.Zeit)
        .ToList();

    private static Guid? Id(SqliteDataReader z, int spalte) =>
        z.IsDBNull(spalte) ? null : Guid.Parse(z.GetString(spalte));

    private static string? Text(Guid? id) => id?.ToString("D");

    private static DateTimeOffset Zeit(string text) =>
        DateTimeOffset.ParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
