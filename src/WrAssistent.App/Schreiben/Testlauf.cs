using System.Text.Json;
using WrAssistent.Daten;
using WrAssistent.DeyeSchreiben;

namespace WrAssistent.App.Schreiben;

/// <summary>Was der Installateur nach einer Änderung am Display gesehen hat.</summary>
public sealed record Sicht(Guid AenderungId, bool Stimmt, DateTimeOffset Zeit);

/// <summary>Bestanden heisst: geschrieben, zurückgeschrieben und beides am Display bestätigt.</summary>
public enum Einzelstand { Offen, Geschrieben, Bestanden }

/// <summary>
/// Der Schreibtest an einem Gerät. Was geschrieben wurde, steht im Änderungsbuch, hier nur, was dazukommt. Gilt für
/// alle Änderungen, die es beim Beginn noch nicht gab.
/// </summary>
/// <param name="AnfangId">Der Gerätestand vom Anfang.</param>
/// <param name="EndeNach">So viele eigene Änderungen gab es beim letzten Vergleich.</param>
public sealed record Testlauf(Guid AnfangId, DateTimeOffset Begonnen, IReadOnlyList<Guid> Davor,
    IReadOnlyList<Sicht> Sichten, Guid? EndeId = null, int EndeNach = 0)
{
    /// <summary>Zuerst Harmloses, die Ströme zuletzt. Quelle: Prüfbericht zu Etappe 3.</summary>
    public static readonly IReadOnlyList<string> Reihenfolge =
    [
        "solar.max", "batterie.schwach", "nutzungszeiten.soc", "batterie.kapazitaet", "solarverkauf",
        "netzladung.aktiv", "nutzungszeiten.netz", "wochentage", "netzladung.strom.betrieb",
        "batterie.entladestrom", "batterie.ladestrom",
    ];

    public static string Schluessel(Guid anlageId) => $"schreibtest.{anlageId:D}";

    public static Testlauf Beginne(Guid anfangId, DateTimeOffset zeit, IEnumerable<Aenderung> bisher) =>
        new(anfangId, zeit, [.. bisher.Select(a => a.Id)], []);

    /// <summary>Null, wenn es keinen gibt. Einen unlesbaren gibt es auch nicht, dann beginnt der Test neu.</summary>
    public static Testlauf? Lies(string? text)
    {
        try
        {
            return text is null ? null : JsonSerializer.Deserialize<Testlauf>(text) is { Davor: not null, Sichten: not null } l
                ? l : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string Text() => JsonSerializer.Serialize(this);

    public Testlauf Mit(Sicht sicht) => this with { Sichten = [.. Sichten, sicht] };

    public Testlauf MitEnde(Guid standId, IEnumerable<Aenderung> alle) =>
        this with { EndeId = standId, EndeNach = Eigene(alle).Count };

    /// <summary>Die Änderungen dieses Tests, in der Reihenfolge von <paramref name="alle"/>.</summary>
    public IReadOnlyList<Aenderung> Eigene(IEnumerable<Aenderung> alle) => [.. alle.Where(a => !Davor.Contains(a.Id))];

    public Sicht? SichtZu(Aenderung a) => Sichten.LastOrDefault(s => s.AenderungId == a.Id);

    /// <summary>Die Änderung, bei der noch niemand aufs Display geschaut hat.</summary>
    /// <param name="laufend">Läuft diese Änderung noch, zählt sie nicht.</param>
    public Aenderung? OffeneSicht(IEnumerable<Aenderung> alle, Guid? laufend) => Eigene(alle).FirstOrDefault(a =>
        a.Stand is Schreibstand.Bestaetigt or Schreibstand.Ungewiss or Schreibstand.Begonnen
        && a.Id != laufend && SichtZu(a) is null);

    /// <summary>Warum nichts mehr geschrieben wird, null solange alles wie erwartet lief.</summary>
    public string? Stoppgrund(IEnumerable<Aenderung> alle)
    {
        foreach (var a in Eigene(alle))
        {
            if (SichtZu(a) is { Stimmt: false })
            {
                return $"{a.Bezeichnung}: Das Display zeigte nicht {a.NachherText}.";
            }

            // Steht noch der alte Wert da, ist nichts geschehen, etwa bei aktiver Sperre am Gerät.
            if (a is { Stand: Schreibstand.NichtUebernommen, Gelesen: { } gelesen } && !gelesen.SequenceEqual(a.Vorher))
            {
                return $"{a.Bezeichnung}: Das Gerät meldete nach dem Schreiben einen unerwarteten Wert.";
            }
        }

        return null;
    }

    public Einzelstand Stand(string sollwertId, IEnumerable<Aenderung> alle)
    {
        var gute = Eigene(alle).Where(a => a.SollwertId == sollwertId && a.Stand == Schreibstand.Bestaetigt
            && SichtZu(a) is { Stimmt: true }).ToList();
        var hin = gute.Where(a => a.MachtRueckgaengig is null).ToList();
        return hin.Any(h => gute.Any(r => r.MachtRueckgaengig == h.Id)) ? Einzelstand.Bestanden
            : hin.Count > 0 ? Einzelstand.Geschrieben : Einzelstand.Offen;
    }

    /// <summary>Der Gerätestand vom letzten Vergleich, null wenn seither etwas geschrieben wurde.</summary>
    public Guid? GueltigesEnde(IEnumerable<Aenderung> alle) => Eigene(alle).Count == EndeNach ? EndeId : null;

    /// <summary>Jedes Register, das nicht mehr steht wie am Anfang.</summary>
    public static IReadOnlyList<string> Unterschiede(IReadOnlyDictionary<ushort, ushort> anfang,
        IReadOnlyDictionary<ushort, ushort> ende, Schreibkarte karte, Func<string, string> feld) =>
        [.. anfang.Keys.Union(ende.Keys).Order().Where(r => Wert(anfang, r) != Wert(ende, r)).Select(r =>
        {
            var eintrag = karte.Register.FirstOrDefault(e => r >= e.Start && r < e.Start + e.Anzahl);
            var name = eintrag is null ? $"Register {r}" : $"{feld(eintrag.Id)} (Register {r})";
            return $"{name}: am Anfang {Wert(anfang, r)}, jetzt {Wert(ende, r)}";
        })];

    private static string Wert(IReadOnlyDictionary<ushort, ushort> register, ushort nummer) =>
        register.TryGetValue(nummer, out var wert) ? $"{wert}" : "nicht gelesen";
}
