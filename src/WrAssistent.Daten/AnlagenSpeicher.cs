using System.Globalization;
using Microsoft.Data.Sqlite;
using WrAssistent.Kern;

namespace WrAssistent.Daten;

public enum Anlagenart { Neu, Bestand }

public enum Schrittstand { Offen, Erledigt, Spaeter }

public enum Entscheid { Offen, Angenommen, Abgelehnt }

/// <param name="Batterietyp">Bezeichnung auf dem Typenschild der Batterie, wie abgeschrieben.</param>
public record Anlage(Guid Id, string Name, string Ort, Anlagenart Art, Eckdaten Eckdaten,
    string Geraetetyp, string Seriennummer, string Firmware, DateTimeOffset Geaendert,
    string Batterietyp = "");

public enum Herkunft { Abgetippt, Ausgelesen }

public record Istwert(Guid AnlageId, string SollwertId, string Wert, DateTimeOffset Zeit, Herkunft Herkunft);

/// <summary>Zu dieser Id ist keine Anlage gespeichert, etwa weil sie inzwischen gelöscht wurde.</summary>
public class AnlageUnbekannt(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

public record Entscheidung(Guid AnlageId, string SollwertId, Entscheid Entscheid, string Begruendung);

public enum Verbindungsart { Automatisch, Solarman, ModbusTcp }

/// <summary>Womit das Gerät einer Anlage zuletzt erreicht wurde. null heisst: nicht bekannt.</summary>
public record Verbindungsdaten(Guid AnlageId, string? IpAdresse, long? LoggerSeriennummer, int? ModbusAdresse,
    Verbindungsart? Verbindungsart, string? LoggerFirmware, string? ModellId);

public class AnlagenSpeicher(Datenbank db)
{
    public IReadOnlyList<Anlage> Alle() => Lies(LiesAnlage,
            "SELECT id, name, ort, art, modell_id, batterie_id, module, wp, cos_phi, weiterer_wechselrichter, " +
            "generator, geraetetyp, seriennummer, firmware, geaendert, batterietyp FROM anlagen")
        .OrderBy(a => a.Name, StringComparer.CurrentCulture)
        .ToList();

    public void Speichere(Anlage a) => db.Transaktion(t => Schreibe(t, a));

    // Kein REPLACE INTO: Das würde die Zeile löschen und damit alles Zugehörige mitreissen.
    internal static int Schreibe(SqliteTransaction t, Anlage a) => t.Fuehre(
        """
        INSERT INTO anlagen (id, name, ort, art, modell_id, batterie_id, module, wp, cos_phi,
            weiterer_wechselrichter, generator, geraetetyp, seriennummer, firmware, geaendert,
            batterietyp)
        VALUES ($id, $name, $ort, $art, $modell, $batterie, $module, $wp, $cosphi,
            $weiterer, $generator, $typ, $seriennummer, $firmware, $geaendert, $batterietyp)
        ON CONFLICT (id) DO UPDATE SET
            name = excluded.name, ort = excluded.ort, art = excluded.art,
            modell_id = excluded.modell_id, batterie_id = excluded.batterie_id,
            module = excluded.module, wp = excluded.wp, cos_phi = excluded.cos_phi,
            weiterer_wechselrichter = excluded.weiterer_wechselrichter, generator = excluded.generator,
            geraetetyp = excluded.geraetetyp, seriennummer = excluded.seriennummer,
            firmware = excluded.firmware, geaendert = excluded.geaendert,
            batterietyp = excluded.batterietyp
        """,
        ("$id", Text(a.Id)), ("$name", a.Name), ("$ort", a.Ort), ("$art", a.Art.ToString()),
        ("$modell", a.Eckdaten.ModellId), ("$batterie", a.Eckdaten.BatterieId),
        ("$module", a.Eckdaten.Module), ("$wp", a.Eckdaten.Wp),
        ("$cosphi", a.Eckdaten.CosPhi?.ToString(CultureInfo.InvariantCulture)),
        ("$weiterer", a.Eckdaten.WeitererWechselrichter), ("$generator", a.Eckdaten.Generator),
        ("$typ", a.Geraetetyp), ("$seriennummer", a.Seriennummer), ("$firmware", a.Firmware),
        ("$geaendert", Text(a.Geaendert)), ("$batterietyp", a.Batterietyp));

    // Schritte, Istwerte und Entscheidungen löscht die Datenbank über die Fremdschlüssel mit.
    /// <returns>Die Dateinamen ihrer Fotos, für <see cref="FotoSpeicher.LoescheDateien"/>.</returns>
    public IReadOnlyList<string> Loesche(Guid id) => db.Loesche(t =>
    {
        var fotos = t.Lies(z => z.GetString(0), "SELECT dateiname FROM fotos WHERE anlage_id = $id", ("$id", Text(id)));
        t.Fuehre("DELETE FROM anlagen WHERE id = $id", ("$id", Text(id)));
        return fotos;
    });

    // Eigene Methoden, nicht Teil von «Anlage»: So kann Speichere die Bemerkung nicht überschreiben.
    public void SetzeBemerkung(Guid anlageId, string text)
    {
        var geaendert = db.Transaktion(t => t.Fuehre("UPDATE anlagen SET bemerkung = $text WHERE id = $id",
            ("$text", text), ("$id", Text(anlageId))));
        if (geaendert == 0)
            throw new AnlageUnbekannt($"Die Anlage {anlageId} gibt es nicht. Es wurde nichts gespeichert.");
    }

    public string Bemerkung(Guid anlageId) => Lies(z => z.GetString(0),
        "SELECT bemerkung FROM anlagen WHERE id = $id", ("$id", Text(anlageId))).SingleOrDefault() ?? "";

    public void SetzeSchritt(Guid anlageId, string schrittId, Schrittstand stand) =>
        SchreibeZurAnlage(anlageId, t => Schreibe(t, anlageId, schrittId, stand));

    /// <summary>
    /// Speichert Werte und Entscheidungen eines Schritts und setzt ihn auf «Erledigt», alles oder nichts.
    /// </summary>
    /// <exception cref="ArgumentException">Eine Ablehnung ohne Begründung, oder etwas gehört zu einer anderen
    /// Anlage.</exception>
    /// <exception cref="AnlageUnbekannt"/>
    public void BestaetigeSchritt(Guid anlageId, string schrittId, IReadOnlyList<Istwert> istwerte,
        IReadOnlyList<Entscheidung> entscheidungen)
    {
        if (istwerte.Any(w => w.AnlageId != anlageId) || entscheidungen.Any(e => e.AnlageId != anlageId))
            throw new ArgumentException("Alle Werte und Entscheidungen müssen zur selben Anlage gehören.");
        foreach (var entscheidung in entscheidungen)
            Pruefe(entscheidung);

        SchreibeZurAnlage(anlageId, t =>
        {
            foreach (var wert in istwerte)
                Schreibe(t, wert);
            foreach (var entscheidung in entscheidungen)
                Schreibe(t, entscheidung);
            Schreibe(t, anlageId, schrittId, Schrittstand.Erledigt);
        });
    }

    public IReadOnlyDictionary<string, Schrittstand> Schritte(Guid anlageId) => Lies(
            z => (Id: z.GetString(0), Stand: Enum.Parse<Schrittstand>(z.GetString(1))),
            "SELECT schritt_id, stand FROM schritte WHERE anlage_id = $anlage",
            ("$anlage", Text(anlageId)))
        .ToDictionary(s => s.Id, s => s.Stand);

    public void SpeichereIstwert(Istwert w) => SchreibeZurAnlage(w.AnlageId, t => Schreibe(t, w));

    /// <summary>Der Wert gilt wieder als nicht abgelesen. Fehlt er schon, geschieht nichts.</summary>
    public void LoescheIstwert(Guid anlageId, string sollwertId) => Schreibe(
        "DELETE FROM istwerte WHERE anlage_id = $anlage AND sollwert_id = $sollwert",
        ("$anlage", Text(anlageId)), ("$sollwert", sollwertId));

    public IReadOnlyList<Istwert> Istwerte(Guid anlageId) => Lies(
        z => new Istwert(anlageId, z.GetString(0), z.GetString(1), Zeit(z.GetString(2)),
            Enum.Parse<Herkunft>(z.GetString(3))),
        "SELECT sollwert_id, wert, zeit, herkunft FROM istwerte WHERE anlage_id = $anlage ORDER BY sollwert_id",
        ("$anlage", Text(anlageId)));

    public void SpeichereEntscheidung(Entscheidung e)
    {
        Pruefe(e);
        SchreibeZurAnlage(e.AnlageId, t => Schreibe(t, e));
    }

    public IReadOnlyList<Entscheidung> Entscheidungen(Guid anlageId) => Lies(
        z => new Entscheidung(anlageId, z.GetString(0), Enum.Parse<Entscheid>(z.GetString(1)), z.GetString(2)),
        "SELECT sollwert_id, entscheid, begruendung FROM entscheidungen WHERE anlage_id = $anlage ORDER BY sollwert_id",
        ("$anlage", Text(anlageId)));

    /// <summary>Ersetzt die bisherigen Verbindungsdaten der Anlage als Ganzes, auch mit null.</summary>
    public void SpeichereVerbindung(Verbindungsdaten v) => SchreibeZurAnlage(v.AnlageId, t => t.Fuehre(
        "INSERT INTO verbindungen (anlage_id, ip_adresse, logger_seriennummer, modbus_adresse, verbindungsart, " +
        "logger_firmware, modell_id) VALUES ($anlage, $ip, $logger, $modbus, $art, $firmware, $modell) " +
        "ON CONFLICT (anlage_id) DO UPDATE SET ip_adresse = excluded.ip_adresse, " +
        "logger_seriennummer = excluded.logger_seriennummer, modbus_adresse = excluded.modbus_adresse, " +
        "verbindungsart = excluded.verbindungsart, logger_firmware = excluded.logger_firmware, " +
        "modell_id = excluded.modell_id",
        ("$anlage", Text(v.AnlageId)), ("$ip", v.IpAdresse), ("$logger", v.LoggerSeriennummer),
        ("$modbus", v.ModbusAdresse), ("$art", v.Verbindungsart?.ToString()), ("$firmware", v.LoggerFirmware),
        ("$modell", v.ModellId)));

    /// <summary>null, wenn zu dieser Anlage noch keine Verbindungsdaten gespeichert sind.</summary>
    public Verbindungsdaten? Verbindung(Guid anlageId) => Lies(
        z => new Verbindungsdaten(anlageId,
            z.IsDBNull(0) ? null : z.GetString(0),
            z.IsDBNull(1) ? null : z.GetInt64(1),
            z.IsDBNull(2) ? null : z.GetInt32(2),
            z.IsDBNull(3) ? null : Enum.Parse<Verbindungsart>(z.GetString(3)),
            z.IsDBNull(4) ? null : z.GetString(4),
            z.IsDBNull(5) ? null : z.GetString(5)),
        "SELECT ip_adresse, logger_seriennummer, modbus_adresse, verbindungsart, logger_firmware, modell_id " +
        "FROM verbindungen WHERE anlage_id = $anlage",
        ("$anlage", Text(anlageId))).SingleOrDefault();

    private static Anlage LiesAnlage(SqliteDataReader z) => new(
        Guid.Parse(z.GetString(0)), z.GetString(1), z.GetString(2), Enum.Parse<Anlagenart>(z.GetString(3)),
        new Eckdaten(z.GetString(4), z.GetString(5), z.GetInt32(6), z.GetInt32(7),
            z.IsDBNull(8) ? null : decimal.Parse(z.GetString(8), CultureInfo.InvariantCulture),
            z.GetBoolean(9), z.GetBoolean(10)),
        z.GetString(11), z.GetString(12), z.GetString(13), Zeit(z.GetString(14)), z.GetString(15));

    private static string Text(Guid id) => id.ToString("D");

    private static string Text(DateTimeOffset zeit) => zeit.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Zeit(string text) =>
        DateTimeOffset.ParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private void Schreibe(string sql, params (string, object?)[] werte) =>
        db.Transaktion(t => t.Fuehre(sql, werte));

    private static void Pruefe(Entscheidung e)
    {
        if (e.Entscheid == Entscheid.Abgelehnt && string.IsNullOrWhiteSpace(e.Begruendung))
            throw new ArgumentException("Eine Ablehnung braucht eine Begründung.", nameof(e));
    }

    private static void Schreibe(SqliteTransaction t, Guid anlageId, string schrittId, Schrittstand stand) => t.Fuehre(
        "INSERT INTO schritte (anlage_id, schritt_id, stand) VALUES ($anlage, $schritt, $stand) " +
        "ON CONFLICT (anlage_id, schritt_id) DO UPDATE SET stand = excluded.stand",
        ("$anlage", Text(anlageId)), ("$schritt", schrittId), ("$stand", stand.ToString()));

    private static void Schreibe(SqliteTransaction t, Istwert w) => t.Fuehre(
        "INSERT INTO istwerte (anlage_id, sollwert_id, wert, zeit, herkunft) " +
        "VALUES ($anlage, $sollwert, $wert, $zeit, $herkunft) " +
        "ON CONFLICT (anlage_id, sollwert_id) DO UPDATE SET " +
        "wert = excluded.wert, zeit = excluded.zeit, herkunft = excluded.herkunft",
        ("$anlage", Text(w.AnlageId)), ("$sollwert", w.SollwertId), ("$wert", w.Wert), ("$zeit", Text(w.Zeit)),
        ("$herkunft", w.Herkunft.ToString()));

    private static void Schreibe(SqliteTransaction t, Entscheidung e) => t.Fuehre(
        "INSERT INTO entscheidungen (anlage_id, sollwert_id, entscheid, begruendung) " +
        "VALUES ($anlage, $sollwert, $entscheid, $begruendung) " +
        "ON CONFLICT (anlage_id, sollwert_id) DO UPDATE SET " +
        "entscheid = excluded.entscheid, begruendung = excluded.begruendung",
        ("$anlage", Text(e.AnlageId)), ("$sollwert", e.SollwertId),
        ("$entscheid", e.Entscheid.ToString()), ("$begruendung", e.Begruendung));

    private void SchreibeZurAnlage(Guid anlageId, Action<SqliteTransaction> arbeit)
    {
        const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
        try
        {
            db.Transaktion(t =>
            {
                arbeit(t);
                return true;
            });
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt($"Die Anlage {anlageId} gibt es nicht. Es wurde nichts gespeichert.", e);
        }
    }

    private List<T> Lies<T>(Func<SqliteDataReader, T> zeile, string sql, params (string, object?)[] werte) =>
        db.Transaktion(t => t.Lies(zeile, sql, werte));
}
