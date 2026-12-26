using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Stellt die Zeilen von «Berechnete Sollwerte» zusammen. Sie zeigt, was von den Eckdaten abhängt oder
/// offen ist. Die übrigen festen Werte stehen bei den Einrichtungsschritten.
/// </summary>
public static class Sollwerttabelle
{
    private const string Ladestrom = "batterie.ladestrom";

    // Mehrere Ids stehen in einer Zeile, solange alle bestätigt sind.
    private static readonly (string Feld, string[] Ids)[] Vorlage =
    [
        ("Batt Capacity", ["batterie.kapazitaet"]),
        ("Max A Charge / Discharge", [Ladestrom, "batterie.entladestrom"]),
        ("Grid Charge, A", ["netzladung.strom.inbetriebnahme"]),
        ("Grid Charge, A im Betrieb", ["netzladung.strom.betrieb"]),
        ("Time Of Use, Batt", ["nutzungszeiten.soc"]),
        ("Low Batt", ["batterie.schwach"]),
        ("Max Solar Power", ["solar.max"]),
        ("Q1 / Q4", ["qu.q1", "qu.q4"]),
    ];

    public static IReadOnlyList<Sollwertinhalt> Baue(IHerstellerModul modul, Eckdaten e, Sollwertsatz satz,
        IReadOnlyList<Schritt> schritte)
    {
        var felder = schritte.SelectMany(s => s.Felder)
            .GroupBy(f => f.SollwertId)
            .ToDictionary(g => g.Key, g => g.First().Name);

        // Nur was ein Schritt auch einstellt: Der Betriebsstrom etwa hat bei Niedervolt keinen eigenen Schritt.
        var werte = satz.Werte.Where(w => felder.ContainsKey(w.Id)).ToDictionary(w => w.Id);
        var zeilen = new List<Sollwertinhalt>();
        foreach (var (feld, ids) in Vorlage)
        {
            var teile = ids.Where(werte.ContainsKey).Select(id => werte[id]).ToList();
            if (teile.Count == 0)
            {
                continue;
            }

            if (teile.Any(IstOffen))
            {
                zeilen.AddRange(teile.Select(w =>
                    Einzeln(teile.Count == 1 ? feld : felder[w.Id], w, modul, e)));
            }
            else
            {
                zeilen.Add(new Sollwertinhalt(feld, Zusammen(teile, e), Rechnung(teile[0], modul, e),
                    Quellen(teile), null));
            }
        }

        // Ein offener Wert darf nie fehlen, auch wenn ihn die Vorlage noch nicht kennt.
        var bekannt = Vorlage.SelectMany(v => v.Ids).ToHashSet();
        zeilen.AddRange(satz.Werte
            .Where(w => IstOffen(w) && !bekannt.Contains(w.Id) && felder.ContainsKey(w.Id))
            .Select(w => Einzeln(felder[w.Id], w, modul, e)));
        return zeilen;
    }

    /// <summary>Der Name in dieser Tabelle, auch für einen einzelnen Wert.</summary>
    public static string Name(string id, IReadOnlyList<Schritt> schritte) =>
        Vorlage.FirstOrDefault(v => v.Ids is [var einzige] && einzige == id).Feld
            ?? schritte.SelectMany(s => s.Felder).FirstOrDefault(f => f.SollwertId == id)?.Name ?? "Weiterer Wert";

    private static bool IstOffen(Sollwert w) => w.Wert is null || w.Status == RegelStatus.Offen;

    private static Sollwertinhalt Einzeln(string feld, Sollwert w, IHerstellerModul modul, Eckdaten e) =>
        IstOffen(w)
            ? new Sollwertinhalt(feld, "offen", OffeneRechnung(w, modul, e),
                w.Wert is null ? "" : Anzeige.Quelle(w.Quelle), w)
            : new Sollwertinhalt(feld, Anzeige.Wert(w.Wert!, w.Einheit), Rechnung(w, modul, e),
                Anzeige.Quelle(w.Quelle), null);

    private static string Zusammen(List<Sollwert> teile, Eckdaten e)
    {
        if (teile[0].Id == "solar.max" && e.Wp == 0)
        {
            return "–";
        }

        var letzter = teile[^1];
        return string.Join(" / ", teile.Select(t => t.Wert!).Distinct()
            .Select(w => w == letzter.Wert ? Anzeige.Wert(w, letzter.Einheit) : Anzeige.Wert(w, null)));
    }

    private static string Rechnung(Sollwert w, IHerstellerModul modul, Eckdaten e)
    {
        var modell = modul.Modelle.First(m => m.Id == e.ModellId);
        var hochvolt = modell.Art == Batterieart.Hochvolt;
        return w.Id switch
        {
            "batterie.kapazitaet" when w.Formel is null => "Hochvolt: fester Wert",
            Ladestrom when hochvolt => $"Fester Wert für {modell.LeistungKw}\u00a0kW",
            Ladestrom => $"Fester Wert für {modell.LeistungKw}\u00a0kW mit {Module(e)}",
            "netzladung.strom.inbetriebnahme" when hochvolt => "Nur für die Inbetriebnahme, danach erhöhen",
            "netzladung.strom.inbetriebnahme" or "netzladung.strom.betrieb" => "Gleich wie Max A Charge",
            "nutzungszeiten.soc" => "Fester Wert, auch im Winter",
            "batterie.schwach" => "Mindestens 2\u00a0% unter Time Of Use",
            "solar.max" when e.Wp == 0 => "Trage links die Leistung der Solarmodule ein",
            "solar.max" => "Leistung der angeschlossenen Module",
            "qu.q1" => $"Aus cos φ {e.CosPhi?.ToString("0.00", CultureInfo.InvariantCulture)}",
            _ => w.Formel ?? "Fester Wert",
        };
    }

    private static string OffeneRechnung(Sollwert w, IHerstellerModul modul, Eckdaten e)
    {
        if (w.Id is "qu.q1" or "qu.q4")
        {
            return "Wähle links den cos φ oder tippe die Vorgabe des Netzbetreibers ein";
        }

        if (w.Wert is null)
        {
            return $"Keine bestätigte Regel für {Fall(modul, e)}";
        }

        var wert = Anzeige.Wert(w.Wert, w.Einheit);
        return (w.Formel is null ? wert : $"{w.Formel} = {wert}") + ", noch nicht bestätigt";
    }

    // «12 kW mit 4 Modulen zu 5.1 kWh»
    private static string Fall(IHerstellerModul modul, Eckdaten e)
    {
        var modell = modul.Modelle.First(m => m.Id == e.ModellId);
        if (modell.Art == Batterieart.Hochvolt)
        {
            return $"{modell.LeistungKw}\u00a0kW";
        }

        var batterie = modul.Batterien.First(b => b.Id == e.BatterieId);
        return $"{modell.LeistungKw}\u00a0kW mit {Module(e)} zu {Anzeige.Batterie(batterie)}";
    }

    private static string Module(Eckdaten e) => e.Module == 1 ? "1\u00a0Modul" : $"{e.Module}\u00a0Modulen";

    // «S. 7» entfällt neben «S. 7, Minus abgeleitet».
    internal static string Quellen(IEnumerable<Sollwert> teile)
    {
        var alle = teile.Select(t => Anzeige.Quelle(t.Quelle)).Distinct().ToList();
        return string.Join(" / ", alle.Where(q => !alle.Any(a => a != q && a.StartsWith(q, StringComparison.Ordinal))));
    }
}
