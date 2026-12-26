using WrAssistent.Kern;

namespace WrAssistent.Deye;

// Ein Schritt, wie er in den Daten steht. NurArt und NurBeiWeiteremWechselrichter
// sagen, für welche Anlagen er gilt.
public sealed record Schrittvorlage(string Id, string Titel, string Menue, string Seite,
    RegelStatus MenueStatus, string Grund, bool Sicherheitsrelevant, Batterieart? NurArt,
    bool NurBeiWeiteremWechselrichter, IReadOnlyList<Feldvorlage> Felder);

// Manche Felder heissen bei Niedervolt und Hochvolt verschieden.
public sealed record Feldvorlage(string NameNiedervolt, string NameHochvolt, string SollwertId);

public static class Schritte
{
    // Ohne bekanntes Modell und passende Batterie gibt es keine Schritte.
    public static IReadOnlyList<Schritt> Fuer(Regelwerk werk,
        IReadOnlyList<Schrittvorlage> vorlagen, Eckdaten e)
    {
        var modell = werk.Modelle.FirstOrDefault(m => m.Id == e.ModellId);
        var batterie = werk.Batterien.FirstOrDefault(b => b.Id == e.BatterieId);
        if (modell is null || batterie is null || modell.Art != batterie.Art)
        {
            return [];
        }

        return [.. vorlagen
            .Where(v => v.NurArt is null || v.NurArt == modell.Art)
            .Where(v => !v.NurBeiWeiteremWechselrichter || e.WeitererWechselrichter)
            .Select((v, i) => new Schritt(i + 1, v.Id, v.Titel, v.Menue, v.Seite,
                [.. v.Felder.Select(f => new Feld(
                    modell.Art == Batterieart.Niedervolt ? f.NameNiedervolt : f.NameHochvolt,
                    f.SollwertId))],
                v.Grund, v.Sicherheitsrelevant, v.MenueStatus))];
    }
}

// Liest deye-schritte.json so streng wie der Regelleser die Regeln.
public static class Schrittleser
{
    private const string Wurzel = "schritte";

    // Diese beiden Schritte haben ein Feld mit ihrer eigenen Id, aber keinen Sollwert.
    private static readonly string[] OhneSollwert = ["sperre", "mikro-inverter"];

    public static IReadOnlyList<Schrittvorlage> LadeEingebettet(Regelwerk werk)
    {
        using var strom = typeof(Schrittleser).Assembly.GetManifestResourceStream("deye-schritte.json")
            ?? throw new RegelFehler(Wurzel, "Die eingebetteten Schritte fehlen.");
        return Lade(strom, werk);
    }

    public static IReadOnlyList<Schrittvorlage> Lade(Stream json, Regelwerk werk)
    {
        using var dokument = Regelleser.Parse(json, Wurzel);
        var wurzel = new Regelleser.Objekt(dokument.RootElement, Wurzel);
        wurzel.NurErlaubt("schritte");

        var regelIds = werk.Regeln.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var vorlagen = new List<Schrittvorlage>();
        foreach (var element in wurzel.Elemente("schritte"))
        {
            var objekt = new Regelleser.Objekt(element, $"schritte[{vorlagen.Count}]");
            var id = objekt.Text("id");
            var vorlage = LiesSchritt(objekt with { Id = id }, id, regelIds);
            if (!ids.Add(id))
            {
                throw new RegelFehler(id, "Die Id kommt doppelt vor.");
            }

            vorlagen.Add(vorlage);
        }

        return vorlagen;
    }

    private static Schrittvorlage LiesSchritt(Regelleser.Objekt o, string id,
        HashSet<string> regelIds)
    {
        o.NurErlaubt("id", "titel", "menue", "seite", "menueStatus", "grund",
            "sicherheitsrelevant", "nurArt", "nurBei", "felder");

        if (o.Hat("nurBei") && o.Text("nurBei") != "weiterer-wechselrichter")
        {
            throw o.Fehler($"Unbekannte Bedingung «{o.Text("nurBei")}».");
        }

        var felder = o.Elemente("felder")
            .Select(e => LiesFeld(new Regelleser.Objekt(e, id), id, regelIds))
            .ToList();

        return new Schrittvorlage(id, o.Text("titel"), o.Text("menue"), o.Text("seite"),
            Regelleser.LiesStatus(o, "menueStatus"), o.Text("grund"),
            o.Wahrheitswert("sicherheitsrelevant"),
            o.Hat("nurArt") ? Regelleser.LiesBatterieart(o, "nurArt") : null,
            o.Hat("nurBei"), felder);
    }

    private static Feldvorlage LiesFeld(Regelleser.Objekt o, string schrittId,
        HashSet<string> regelIds)
    {
        o.NurErlaubt("name", "sollwert");
        var sollwert = o.Text("sollwert");
        var bekannt = OhneSollwert.Contains(schrittId)
            ? sollwert == schrittId
            : regelIds.Contains(sollwert);
        if (!bekannt)
        {
            throw o.Fehler($"Unbekannter Sollwert «{sollwert}».");
        }

        if (!o.IstObjekt("name"))
        {
            var name = o.Text("name");
            return new Feldvorlage(name, name, sollwert);
        }

        var namen = o.Kind("name");
        namen.NurErlaubt("niedervolt", "hochvolt");
        return new Feldvorlage(namen.Text("niedervolt"), namen.Text("hochvolt"), sollwert);
    }
}
