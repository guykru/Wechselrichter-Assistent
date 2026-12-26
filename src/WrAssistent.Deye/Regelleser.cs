using System.Globalization;
using System.Text.Json;
using WrAssistent.Kern;

namespace WrAssistent.Deye;

public sealed record Regelwerk(string Version, IReadOnlyList<DeyeModell> Modelle,
    IReadOnlyList<DeyeBatterie> Batterien, IReadOnlyList<Regel> Regeln);

// GeraeteMaxA ist eine Gerätegrenze, kein Sollwert.
public sealed record DeyeModell(string Id, string Name, int LeistungKw, Batterieart Art,
    int GeraeteMaxA, Quelle Quelle, RegelStatus Status)
    : Modell(Id, Name, LeistungKw, Art, GeraeteMaxA);

public sealed record DeyeBatterie(string Id, string Name, Batterieart Art, int KapazitaetAh,
    Quelle Quelle, RegelStatus Status)
    : Batterietyp(Id, Name, Art, KapazitaetAh);

public sealed record Regel(string Id, string? Einheit, Quelle Quelle, RegelStatus Status,
    Regelwert Wert);

// Wie der Wert einer Regel entsteht. Die JSON-Eigenschaft «art» wählt den Typ.
public abstract record Regelwert;

// art «festwert»
public sealed record Festwert(string Text) : Regelwert;

// art «module-mal-ah»: Modulzahl × Ah des gewählten Batteriemoduls
public sealed record ModuleMalAh : Regelwert;

// art «stromtabelle»: Fehlt eine Kombination, ist der Wert offen.
public sealed record Stromtabelle(IReadOnlyList<Stromeintrag> Eintraege) : Regelwert;

// Module ist bei Hochvolt null: Der Eintrag gilt für jede Modulzahl.
public sealed record Stromeintrag(string ModellId, string BatterieId, int? Module, int Ampere,
    Quelle Quelle, RegelStatus Status);

// art «wie-regel»: gleicher Wert, Status und Quelle wie die genannte Regel
public sealed record WieRegel(string RegelId) : Regelwert;

// art «wp-aus-eckdaten»
public sealed record WpAusEckdaten : Regelwert;

// art «cosphi»: Fehlt der cos φ der Eckdaten, ist der Wert offen.
public sealed record CosPhiTabelle(IReadOnlyList<CosPhiEintrag> Eintraege) : Regelwert;

public sealed record CosPhiEintrag(decimal CosPhi, string Wert, Quelle Quelle, RegelStatus Status);

// art «nach-batterieart»
public sealed record NachBatterieart(Regelwert Niedervolt, Regelwert Hochvolt) : Regelwert;

public sealed class RegelFehler(string id, string meldung) : Exception($"{id}: {meldung}")
{
    public string Id { get; } = id;
}

public static class Regelleser
{
    private const string Wurzel = "regelwerk";

    private static readonly decimal[] ErlaubteCosPhi = [0.90m, 0.92m, 0.95m];

    public static Regelwerk LadeEingebettet()
    {
        using var strom = typeof(Regelleser).Assembly.GetManifestResourceStream("deye-regeln.json")
            ?? throw new RegelFehler(Wurzel, "Die eingebetteten Regeln fehlen.");
        return Lade(strom);
    }

    public static Regelwerk Lade(Stream json)
    {
        JsonDocument dokument;
        try
        {
            dokument = JsonDocument.Parse(json);
        }
        catch (JsonException fehler)
        {
            throw new RegelFehler(Wurzel, $"Kein gültiges JSON. {fehler.Message}");
        }

        using (dokument)
        {
            var werk = new Objekt(dokument.RootElement, Wurzel);
            werk.NurErlaubt("version", "modelle", "batterien", "regeln");

            var version = werk.Text("version", "version");
            var modelle = Liste(werk, "modelle", LiesModell, m => m.Id);
            var batterien = Liste(werk, "batterien", LiesBatterie, b => b.Id);
            var regeln = Liste(werk, "regeln", LiesRegel, r => r.Id);

            PruefeVerweise(regeln);
            PruefeStromtabellen(regeln, modelle, batterien);

            return new Regelwerk(version, modelle, batterien, regeln);
        }
    }

    private static List<T> Liste<T>(Objekt werk, string name, Func<Objekt, string, T> lies,
        Func<T, string> id)
    {
        var liste = new List<T>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in werk.Elemente(name, name))
        {
            var stelle = $"{name}[{liste.Count}]";
            var objekt = new Objekt(element, stelle);
            var eigeneId = objekt.Text("id");
            var eintrag = lies(objekt with { Id = eigeneId }, eigeneId);
            if (!ids.Add(id(eintrag)))
            {
                throw new RegelFehler(eigeneId, "Die Id kommt doppelt vor.");
            }

            liste.Add(eintrag);
        }

        return liste;
    }

    private static DeyeModell LiesModell(Objekt o, string id)
    {
        o.NurErlaubt("id", "name", "leistungKw", "art", "geraeteMaxA", "quelle", "status");
        return new DeyeModell(id, o.Text("name"), o.Zahl("leistungKw"), LiesBatterieart(o),
            o.Zahl("geraeteMaxA"), LiesQuelle(o), LiesStatus(o));
    }

    private static DeyeBatterie LiesBatterie(Objekt o, string id)
    {
        o.NurErlaubt("id", "name", "art", "kapazitaetAh", "quelle", "status");
        return new DeyeBatterie(id, o.Text("name"), LiesBatterieart(o), o.Zahl("kapazitaetAh"),
            LiesQuelle(o), LiesStatus(o));
    }

    private static Regel LiesRegel(Objekt o, string id)
    {
        o.NurErlaubt("id", "einheit", "quelle", "status", "wert");
        var einheit = o.Hat("einheit") ? o.Text("einheit") : null;
        return new Regel(id, einheit, LiesQuelle(o), LiesStatus(o),
            LiesWert(o.Kind("wert"), darfVerzweigen: true));
    }

    private static Regelwert LiesWert(Objekt o, bool darfVerzweigen)
    {
        var art = o.Text("art");
        switch (art)
        {
            case "festwert":
                o.NurErlaubt("art", "text");
                return new Festwert(o.Text("text"));
            case "module-mal-ah":
                o.NurErlaubt("art");
                return new ModuleMalAh();
            case "wp-aus-eckdaten":
                o.NurErlaubt("art");
                return new WpAusEckdaten();
            case "wie-regel":
                o.NurErlaubt("art", "regel");
                return new WieRegel(o.Text("regel"));
            case "stromtabelle":
                o.NurErlaubt("art", "eintraege");
                return new Stromtabelle([.. o.Elemente("eintraege")
                    .Select(e => LiesStromeintrag(new Objekt(e, o.Id)))]);
            case "cosphi":
                o.NurErlaubt("art", "eintraege");
                return LiesCosPhiTabelle(o);
            case "nach-batterieart" when darfVerzweigen:
                o.NurErlaubt("art", "niedervolt", "hochvolt");
                return new NachBatterieart(
                    LiesWert(o.Kind("niedervolt"), darfVerzweigen: false),
                    LiesWert(o.Kind("hochvolt"), darfVerzweigen: false));
            default:
                throw o.Fehler($"Unbekannte oder hier nicht erlaubte Art «{art}».");
        }
    }

    private static Stromeintrag LiesStromeintrag(Objekt o)
    {
        o.NurErlaubt("modell", "batterie", "module", "ampere", "quelle", "status");
        int? module = o.Hat("module") ? o.Zahl("module") : null;
        return new Stromeintrag(o.Text("modell"), o.Text("batterie"), module, o.Zahl("ampere"),
            LiesQuelle(o), LiesStatus(o));
    }

    private static CosPhiTabelle LiesCosPhiTabelle(Objekt tabelle)
    {
        var eintraege = new List<CosPhiEintrag>();
        foreach (var element in tabelle.Elemente("eintraege"))
        {
            var o = new Objekt(element, tabelle.Id);
            o.NurErlaubt("cosPhi", "wert", "quelle", "status");
            var cosPhi = Dezimal(o, "cosPhi");
            if (!ErlaubteCosPhi.Contains(cosPhi))
            {
                throw o.Fehler("cos φ muss 0.90, 0.92 oder 0.95 sein.");
            }

            if (eintraege.Any(e => e.CosPhi == cosPhi))
            {
                throw o.Fehler($"cos φ {cosPhi.ToString(CultureInfo.InvariantCulture)} kommt doppelt vor.");
            }

            Dezimal(o, "wert");
            eintraege.Add(new CosPhiEintrag(cosPhi, o.Text("wert"), LiesQuelle(o), LiesStatus(o)));
        }

        return new CosPhiTabelle(eintraege);
    }

    // Zahlen mit Punkt. Ein Komma wird abgelehnt, nicht umgedeutet.
    private static decimal Dezimal(Objekt o, string name) =>
        decimal.TryParse(o.Text(name), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var zahl)
            ? zahl
            : throw o.Fehler($"«{name}» ist keine Zahl mit Punkt.");

    private static Quelle LiesQuelle(Objekt o)
    {
        var quelle = o.Kind("quelle");
        quelle.NurErlaubt("dokument", "stelle");
        return new Quelle(quelle.Text("dokument"), quelle.Text("stelle"));
    }

    private static RegelStatus LiesStatus(Objekt o) => o.Text("status") switch
    {
        "bestätigt" => RegelStatus.Bestaetigt,
        "offen" => RegelStatus.Offen,
        var anderer => throw o.Fehler($"Unbekannter Status «{anderer}»."),
    };

    private static Batterieart LiesBatterieart(Objekt o) => o.Text("art") switch
    {
        "niedervolt" => Batterieart.Niedervolt,
        "hochvolt" => Batterieart.Hochvolt,
        var andere => throw o.Fehler($"Unbekannte Batterieart «{andere}»."),
    };

    private static IEnumerable<Regelwert> Zweige(Regelwert wert) =>
        wert is NachBatterieart n ? [n.Niedervolt, n.Hochvolt] : [wert];

    private static void PruefeVerweise(List<Regel> regeln)
    {
        var nachId = regeln.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var geprueft = new HashSet<string>(StringComparer.Ordinal);
        var offen = new HashSet<string>(StringComparer.Ordinal);

        void Folge(Regel regel)
        {
            if (geprueft.Contains(regel.Id))
            {
                return;
            }

            if (!offen.Add(regel.Id))
            {
                throw new RegelFehler(regel.Id, "Die Verweise bilden einen Kreis.");
            }

            foreach (var verweis in Zweige(regel.Wert).OfType<WieRegel>())
            {
                Folge(nachId.TryGetValue(verweis.RegelId, out var ziel)
                    ? ziel
                    : throw new RegelFehler(regel.Id, $"Unbekannte Regel «{verweis.RegelId}»."));
            }

            geprueft.Add(regel.Id);
        }

        regeln.ForEach(Folge);
    }

    private static void PruefeStromtabellen(List<Regel> regeln, List<DeyeModell> modelle,
        List<DeyeBatterie> batterien)
    {
        foreach (var regel in regeln)
        {
            foreach (var tabelle in Zweige(regel.Wert).OfType<Stromtabelle>())
            {
                var schluessel = new HashSet<(string, string, int?)>();
                foreach (var e in tabelle.Eintraege)
                {
                    RegelFehler Fehler(string meldung) => new(regel.Id,
                        $"Eintrag {e.ModellId}/{e.BatterieId}/{e.Module}: {meldung}");

                    var modell = modelle.Find(m => m.Id == e.ModellId)
                        ?? throw Fehler("Unbekanntes Modell.");
                    var batterie = batterien.Find(b => b.Id == e.BatterieId)
                        ?? throw Fehler("Unbekannte Batterie.");
                    if (modell.Art != batterie.Art)
                    {
                        throw Fehler("Die Batterie passt nicht zum Modell.");
                    }

                    if ((modell.Art == Batterieart.Niedervolt) != e.Module.HasValue)
                    {
                        throw Fehler("Die Modulzahl gehört zu Niedervolt und nur dorthin.");
                    }

                    if (e.Ampere > modell.GeraeteMaxA)
                    {
                        throw Fehler($"{e.Ampere} A liegen über der Gerätegrenze.");
                    }

                    if (!schluessel.Add((e.ModellId, e.BatterieId, e.Module)))
                    {
                        throw Fehler("Die Kombination kommt doppelt vor.");
                    }
                }
            }
        }
    }

    // Ein JSON-Objekt und die Id, unter der seine Fehler gemeldet werden.
    private sealed record Objekt
    {
        private readonly JsonElement _element;

        public Objekt(JsonElement element, string id)
        {
            _element = element;
            Id = id;
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw Fehler("Hier wird ein Objekt erwartet.");
            }
        }

        public string Id { get; init; }

        public RegelFehler Fehler(string meldung) => new(Id, meldung);

        // Lehnt unbekannte und doppelte Eigenschaften ab.
        public void NurErlaubt(params string[] namen)
        {
            var gesehen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var eigenschaft in _element.EnumerateObject())
            {
                if (!namen.Contains(eigenschaft.Name))
                {
                    throw Fehler($"Unbekannte Eigenschaft «{eigenschaft.Name}».");
                }

                if (!gesehen.Add(eigenschaft.Name))
                {
                    throw Fehler($"Eigenschaft «{eigenschaft.Name}» kommt doppelt vor.");
                }
            }
        }

        public bool Hat(string name) => _element.TryGetProperty(name, out _);

        public string Text(string name, string? fehlerId = null) =>
            _element.TryGetProperty(name, out var wert)
            && wert.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(wert.GetString())
                ? wert.GetString()!
                : throw new RegelFehler(fehlerId ?? Id, $"«{name}» fehlt oder ist kein Text.");

        public int Zahl(string name) =>
            _element.TryGetProperty(name, out var wert)
            && wert.ValueKind == JsonValueKind.Number
            && wert.TryGetInt32(out var zahl)
            && zahl > 0
                ? zahl
                : throw Fehler($"«{name}» fehlt oder ist keine positive ganze Zahl.");

        public Objekt Kind(string name) =>
            _element.TryGetProperty(name, out var wert) && wert.ValueKind == JsonValueKind.Object
                ? new Objekt(wert, Id)
                : throw Fehler($"«{name}» fehlt.");

        public IEnumerable<JsonElement> Elemente(string name, string? fehlerId = null) =>
            _element.TryGetProperty(name, out var wert)
            && wert.ValueKind == JsonValueKind.Array
            && wert.GetArrayLength() > 0
                ? wert.EnumerateArray()
                : throw new RegelFehler(fehlerId ?? Id, $"«{name}» fehlt oder ist leer.");
    }
}
