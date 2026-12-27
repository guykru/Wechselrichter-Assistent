using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WrAssistent.Kern;

namespace WrAssistent.Daten;

/// <summary>Begonnen heisst: Der Befehl ist vielleicht hinaus, das Ergebnis kennt niemand.</summary>
public enum Schreibstand { Begonnen, Bestaetigt, NichtUebernommen, Abgelehnt, Ungewiss }

/// <summary>Alle gelesenen Register eines Geräts, unmittelbar vor einer Änderung.</summary>
public record Geraetestand(Guid Id, Guid AnlageId, DateTimeOffset Zeit, string ModellId, string Seriennummer,
    string Firmware, IReadOnlyDictionary<ushort, ushort> Register);

/// <summary>Eine Änderung am Gerät.</summary>
/// <param name="WertStatus">Ob der neue Wert aus einer bestätigten Regel stammt.</param>
/// <param name="Vorher">Rohwerte ab <paramref name="Start"/>. Daneben steht derselbe Wert zum Lesen.</param>
/// <param name="Gelesen">Rohwerte nach dem Schreiben, null wenn das Gerät nicht mehr antwortete.</param>
public record Aenderung(Guid Id, Guid AnlageId, Guid GeraetestandId, string SollwertId, string Bezeichnung,
    RegelStatus WertStatus, ushort Start, IReadOnlyList<ushort> Vorher, IReadOnlyList<ushort> Nachher,
    IReadOnlyList<ushort>? Gelesen, string VorherText, string NachherText, string GelesenText, Schreibstand Stand,
    string Hinweis, DateTimeOffset Begonnen, DateTimeOffset? Beendet, Guid? MachtRueckgaengig)
{
    /// <summary>Das Ergebnis ist unbekannt, und keine spätere bestätigte Änderung derselben Einstellung klärt, was gilt.</summary>
    public bool IstUngeklaert(IEnumerable<Aenderung> alle) => Stand is Schreibstand.Begonnen or Schreibstand.Ungewiss
        && !alle.Any(a => a.SollwertId == SollwertId && a.Stand == Schreibstand.Bestaetigt && a.Begonnen > Begonnen);
}

/// <summary>
/// Hält jede Änderung am Gerät fest, bevor sie hinausgeht. Einzelne Einträge lassen sich nicht löschen,
/// sie verschwinden nur mit ihrer Anlage.
/// </summary>
public class Aenderungsbuch(Datenbank db)
{
    private const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY

    /// <summary>Speichert beides oder nichts. Erst danach darf der Befehl hinaus.</summary>
    public void Beginne(Geraetestand stand, Aenderung a)
    {
        if (a.GeraetestandId != stand.Id || a.AnlageId != stand.AnlageId)
            throw new ArgumentException("Die Änderung gehört nicht zu diesem Gerätestand.", nameof(a));
        if (a.Stand != Schreibstand.Begonnen || a.Beendet is not null || a.Gelesen is not null)
            throw new ArgumentException("Eine neue Änderung hat noch kein Ergebnis.", nameof(a));

        try
        {
            db.Transaktion(t => Schreibe(t, stand) + Schreibe(t, a));
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }
    }

    /// <summary>Hält einen Gerätestand ohne Änderung fest, etwa den Anfang eines Schreibtests.</summary>
    /// <exception cref="AnlageUnbekannt"/>
    public void Merke(Geraetestand stand)
    {
        try
        {
            db.Transaktion(t => Schreibe(t, stand));
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }
    }

    /// <exception cref="InvalidOperationException">Die Änderung gibt es nicht, oder sie hat schon ein Ergebnis.</exception>
    public void Beende(Guid id, Schreibstand stand, IReadOnlyList<ushort>? gelesen, string gelesenText, string hinweis,
        DateTimeOffset zeit)
    {
        if (stand == Schreibstand.Begonnen)
            throw new ArgumentException("Zum Beenden braucht es ein Ergebnis.", nameof(stand));

        var geaendert = db.Transaktion(t => t.Fuehre(
            "UPDATE aenderungen SET stand = $stand, gelesen = $gelesen, gelesen_text = $text, hinweis = $hinweis, " +
            "beendet = $zeit WHERE id = $id AND stand = 'Begonnen'",
            ("$stand", stand.ToString()), ("$gelesen", gelesen is null ? null : Text(gelesen)), ("$text", gelesenText),
            ("$hinweis", hinweis), ("$zeit", Text(zeit)), ("$id", Text(id))));
        if (geaendert != 1)
            throw new InvalidOperationException("Diese Änderung gibt es nicht, oder sie hat schon ein Ergebnis.");
    }

    /// <summary>Alle Änderungen, die neuste zuerst.</summary>
    public IReadOnlyList<Aenderung> Alle() => Lies("");

    public IReadOnlyList<Aenderung> Alle(Guid anlageId) =>
        Lies(" WHERE anlage_id = $anlage", ("$anlage", Text(anlageId)));

    public Geraetestand? Stand(Guid id) => db.Transaktion(t => t.Lies(
        z => new Geraetestand(id, Guid.Parse(z.GetString(0)), Zeit(z.GetString(1)), z.GetString(2), z.GetString(3),
            z.GetString(4), JsonSerializer.Deserialize<Dictionary<ushort, ushort>>(z.GetString(5))!),
        "SELECT anlage_id, zeit, modell_id, seriennummer, firmware, register FROM geraetestaende WHERE id = $id",
        ("$id", Text(id)))).SingleOrDefault();

    private static int Schreibe(SqliteTransaction t, Geraetestand s) => t.Fuehre(
        "INSERT INTO geraetestaende (id, anlage_id, zeit, modell_id, seriennummer, firmware, register) " +
        "VALUES ($id, $anlage, $zeit, $modell, $serie, $firmware, $register)",
        ("$id", Text(s.Id)), ("$anlage", Text(s.AnlageId)), ("$zeit", Text(s.Zeit)), ("$modell", s.ModellId),
        ("$serie", s.Seriennummer), ("$firmware", s.Firmware),
        ("$register", JsonSerializer.Serialize(new SortedDictionary<ushort, ushort>(s.Register.ToDictionary()))));

    private static int Schreibe(SqliteTransaction t, Aenderung a) => t.Fuehre(
        "INSERT INTO aenderungen (id, anlage_id, geraetestand_id, sollwert_id, bezeichnung, wert_status, start, vorher, " +
        "nachher, gelesen, vorher_text, nachher_text, gelesen_text, stand, hinweis, begonnen, beendet, macht_rueckgaengig) " +
        "VALUES ($id, $anlage, $geraet, $sollwert, $name, $status, $start, $vorher, $nachher, NULL, $vorherText, " +
        "$nachherText, '', $stand, $hinweis, $begonnen, NULL, $rueck)",
        ("$id", Text(a.Id)), ("$anlage", Text(a.AnlageId)), ("$geraet", Text(a.GeraetestandId)),
        ("$sollwert", a.SollwertId), ("$name", a.Bezeichnung), ("$status", a.WertStatus.ToString()), ("$start", (int)a.Start),
        ("$vorher", Text(a.Vorher)), ("$nachher", Text(a.Nachher)), ("$vorherText", a.VorherText),
        ("$nachherText", a.NachherText), ("$stand", a.Stand.ToString()), ("$hinweis", a.Hinweis),
        ("$begonnen", Text(a.Begonnen)), ("$rueck", a.MachtRueckgaengig is { } r ? Text(r) : null));

    // Sortiert wird hier: Als Text verglichen, stünden Zeiten mit verschiedenem Offset falsch.
    private List<Aenderung> Lies(string wo, params (string, object?)[] werte) => db.Transaktion(t => t.Lies(
            z => new Aenderung(Guid.Parse(z.GetString(0)), Guid.Parse(z.GetString(1)), Guid.Parse(z.GetString(2)),
                z.GetString(3), z.GetString(4), Enum.Parse<RegelStatus>(z.GetString(5)), (ushort)z.GetInt32(6),
                Roh(z.GetString(7)), Roh(z.GetString(8)), z.IsDBNull(9) ? null : Roh(z.GetString(9)), z.GetString(10),
                z.GetString(11), z.GetString(12), Enum.Parse<Schreibstand>(z.GetString(13)), z.GetString(14),
                Zeit(z.GetString(15)), z.IsDBNull(16) ? null : Zeit(z.GetString(16)),
                z.IsDBNull(17) ? null : Guid.Parse(z.GetString(17))),
            "SELECT id, anlage_id, geraetestand_id, sollwert_id, bezeichnung, wert_status, start, vorher, nachher, " +
            "gelesen, vorher_text, nachher_text, gelesen_text, stand, hinweis, begonnen, beendet, macht_rueckgaengig " +
            "FROM aenderungen" + wo + " ORDER BY rowid DESC", werte))
        .OrderByDescending(a => a.Begonnen)
        .ToList();

    private static string Text(Guid id) => id.ToString("D");

    private static string Text(DateTimeOffset zeit) => zeit.ToString("O", CultureInfo.InvariantCulture);

    private static string Text(IReadOnlyList<ushort> werte) =>
        string.Join(' ', werte.Select(w => w.ToString(CultureInfo.InvariantCulture)));

    private static ushort[] Roh(string text) =>
        [.. text.Split(' ').Select(w => ushort.Parse(w, CultureInfo.InvariantCulture))];

    private static DateTimeOffset Zeit(string text) =>
        DateTimeOffset.ParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
