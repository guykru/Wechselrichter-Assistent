using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Ein Wert, den der Installateur für genau diese Kombination eingegeben hat.</summary>
public record Vorgabe(string ModellId, string BatterieId, int Module, string SollwertId, string Wert,
    DateTimeOffset Zeit);

/// <summary>
/// Merkt sich die Werte des Installateurs, wo die Regeln keinen haben, als Vorschlag für die nächste gleiche
/// Anlage. Gerechnet oder auf andere Kombinationen übertragen wird nichts.
/// </summary>
public class VorgabenSpeicher(Datenbank db)
{
    private const string Auswahl = "SELECT modell_id, batterie_id, module, sollwert_id, wert, zeit FROM vorgaben";

    private const string Schluessel =
        " WHERE modell_id = $modell AND batterie_id = $batterie AND module = $module AND sollwert_id = $sollwert";

    /// <summary>Ersetzt den bisherigen Wert derselben Kombination.</summary>
    public void Speichere(Vorgabe v) => db.Transaktion(t => t.Fuehre(
        "INSERT INTO vorgaben (modell_id, batterie_id, module, sollwert_id, wert, zeit) " +
        "VALUES ($modell, $batterie, $module, $sollwert, $wert, $zeit) " +
        "ON CONFLICT (modell_id, batterie_id, module, sollwert_id) DO UPDATE SET " +
        "wert = excluded.wert, zeit = excluded.zeit",
        [
            .. Werte(v.ModellId, v.BatterieId, v.Module, v.SollwertId),
            ("$wert", v.Wert), ("$zeit", v.Zeit.ToString("O", CultureInfo.InvariantCulture)),
        ]));

    public Vorgabe? Lies(string modellId, string batterieId, int module, string sollwertId) =>
        db.Transaktion(t => t.Lies(LiesVorgabe, Auswahl + Schluessel,
            Werte(modellId, batterieId, module, sollwertId))).SingleOrDefault();

    public IReadOnlyList<Vorgabe> Alle() => db.Transaktion(t =>
        t.Lies(LiesVorgabe, Auswahl + " ORDER BY modell_id, batterie_id, module, sollwert_id"));

    public void Loesche(string modellId, string batterieId, int module, string sollwertId) =>
        db.Transaktion(t => t.Fuehre("DELETE FROM vorgaben" + Schluessel,
            Werte(modellId, batterieId, module, sollwertId)));

    private static (string, object?)[] Werte(string modellId, string batterieId, int module, string sollwertId) =>
        [("$modell", modellId), ("$batterie", batterieId), ("$module", module), ("$sollwert", sollwertId)];

    private static Vorgabe LiesVorgabe(SqliteDataReader z) => new(z.GetString(0), z.GetString(1), z.GetInt32(2),
        z.GetString(3), z.GetString(4),
        DateTimeOffset.ParseExact(z.GetString(5), "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
}
