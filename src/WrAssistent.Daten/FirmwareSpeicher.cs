using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WrAssistent.Daten;

/// <summary>Die zuletzt am Gerät gelesene Firmware einer Anlage.</summary>
/// <param name="Seriennummer">Die des gelesenen Geräts. Wird es ersetzt, gilt der Stand nicht mehr.</param>
public record Firmwarestand(Guid AnlageId, string ModellId, string Seriennummer, string Main, string Hmi,
    DateTimeOffset Zeit);

/// <summary>Eine Version, die Deye laut dem Installateur für ein Modell bestätigt hat.</summary>
/// <param name="Geraetetyp">Bezeichnung laut Typenschild, leer für alle Geräte des Modells.</param>
/// <param name="Hmi">Leer, wenn Deye nur MAIN genannt hat.</param>
/// <param name="Quelle">Woher die Angabe kommt. Pflicht.</param>
public record Firmwarefreigabe(string ModellId, string Geraetetyp, string Main, string Hmi, string Quelle,
    DateTimeOffset Zeit)
{
    /// <summary>«SUN-12K-SG04LP3-EU» und «sun 12k sg04lp3 eu» meinen dasselbe Gerät.</summary>
    public static string Kern(string geraetetyp) =>
        string.Concat(geraetetyp.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}

/// <summary>Für dieses Modell und diese Bezeichnung ist schon eine Version eingetragen.</summary>
public class FreigabeVorhanden(string meldung) : Exception(meldung);

/// <summary>Gelesene Firmware je Anlage und bestätigte Versionen je Modell.</summary>
public class FirmwareSpeicher(Datenbank db)
{
    /// <summary>Ersetzt den bisherigen Stand der Anlage.</summary>
    /// <exception cref="AnlageUnbekannt"/>
    public void Merke(Firmwarestand s)
    {
        const int Fremdschluessel = 787; // SQLITE_CONSTRAINT_FOREIGNKEY
        try
        {
            db.Transaktion(t => t.Fuehre(
                "INSERT INTO firmware_staende (anlage_id, modell_id, seriennummer, main, hmi, zeit) " +
                "VALUES ($anlage, $modell, $serie, $main, $hmi, $zeit) " +
                "ON CONFLICT (anlage_id) DO UPDATE SET modell_id = excluded.modell_id, " +
                "seriennummer = excluded.seriennummer, main = excluded.main, hmi = excluded.hmi, zeit = excluded.zeit",
                ("$anlage", s.AnlageId.ToString("D")), ("$modell", s.ModellId), ("$serie", s.Seriennummer),
                ("$main", s.Main), ("$hmi", s.Hmi), ("$zeit", Text(s.Zeit))));
        }
        catch (SqliteException e) when (e.SqliteExtendedErrorCode == Fremdschluessel)
        {
            throw new AnlageUnbekannt("Diese Anlage gibt es nicht mehr. Es wurde nichts gespeichert.", e);
        }
    }

    public IReadOnlyDictionary<Guid, Firmwarestand> Staende() => db.Transaktion(t => t.Lies(
            z => new Firmwarestand(Guid.Parse(z.GetString(0)), z.GetString(1), z.GetString(2), z.GetString(3),
                z.GetString(4), Zeit(z.GetString(5))),
            "SELECT anlage_id, modell_id, seriennummer, main, hmi, zeit FROM firmware_staende"))
        .ToDictionary(s => s.AnlageId);

    public IReadOnlyList<Firmwarefreigabe> Freigaben() => db.Transaktion(t => t.Lies(
        z => new Firmwarefreigabe(z.GetString(0), z.GetString(1), z.GetString(2), z.GetString(3), z.GetString(4),
            Zeit(z.GetString(5))),
        "SELECT modell_id, geraetetyp, main, hmi, quelle, zeit FROM firmware_freigaben ORDER BY modell_id, geraetetyp"));

    /// <param name="alt">Der Eintrag, den <paramref name="neu"/> ersetzt. Null für einen zusätzlichen.</param>
    /// <exception cref="ArgumentException">Ohne Quelle wird nichts gespeichert.</exception>
    /// <exception cref="FreigabeVorhanden"/>
    public void Speichere(Firmwarefreigabe neu, Firmwarefreigabe? alt = null)
    {
        if (string.IsNullOrWhiteSpace(neu.Quelle))
            throw new ArgumentException("Eine bestätigte Version braucht eine Quelle.", nameof(neu));
        db.Transaktion(t =>
        {
            if (alt is not null)
                Loesche(t, alt);
            // Der Schlüssel der Tabelle fängt nur Gross und Klein ab, der Vergleich übergeht auch Striche und Leerschläge.
            var kern = Firmwarefreigabe.Kern(neu.Geraetetyp);
            if (t.Lies(z => z.GetString(0), "SELECT geraetetyp FROM firmware_freigaben WHERE modell_id = $modell",
                    ("$modell", neu.ModellId)).Any(typ => Firmwarefreigabe.Kern(typ) == kern))
                throw new FreigabeVorhanden(
                    "Für dieses Modell und diese Bezeichnung gibt es schon einen Eintrag. Ändere jenen.");
            return t.Fuehre(
                "INSERT INTO firmware_freigaben (modell_id, geraetetyp, main, hmi, quelle, zeit) " +
                "VALUES ($modell, $typ, $main, $hmi, $quelle, $zeit)",
                ("$modell", neu.ModellId), ("$typ", neu.Geraetetyp), ("$main", neu.Main), ("$hmi", neu.Hmi),
                ("$quelle", neu.Quelle), ("$zeit", Text(neu.Zeit)));
        });
    }

    public void Loesche(Firmwarefreigabe f) => db.Transaktion(t => Loesche(t, f));

    private static int Loesche(SqliteTransaction t, Firmwarefreigabe f) => t.Fuehre(
        "DELETE FROM firmware_freigaben WHERE modell_id = $modell AND geraetetyp = $typ",
        ("$modell", f.ModellId), ("$typ", f.Geraetetyp));

    private static string Text(DateTimeOffset zeit) => zeit.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Zeit(string text) =>
        DateTimeOffset.ParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
