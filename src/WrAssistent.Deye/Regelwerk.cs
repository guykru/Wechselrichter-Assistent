using WrAssistent.Kern;

namespace WrAssistent.Deye;

public sealed record Regelwerk(string Version, IReadOnlyList<DeyeModell> Modelle,
    IReadOnlyList<DeyeBatterie> Batterien, IReadOnlyList<Regel> Regeln);

// GeraeteMaxA ist eine Gerätegrenze, kein Sollwert.
public sealed record DeyeModell(string Id, string Name, decimal LeistungKw, Batterieart Art,
    int GeraeteMaxA, Quelle Quelle, RegelStatus Status)
    : Modell(Id, Name, LeistungKw, Art, GeraeteMaxA);

public sealed record DeyeBatterie(string Id, string Name, Batterieart Art, int KapazitaetAh,
    Quelle Quelle, RegelStatus Status)
    : Batterietyp(Id, Name, Art, KapazitaetAh);

// NurEinrichtung: Das Gerät stellt es selbst zurück, die Prüfung fragt nicht danach.
public sealed record Regel(string Id, string? Einheit, Quelle Quelle, RegelStatus Status,
    Regelwert Wert, bool NurBeiWeiteremWechselrichter = false, bool NurEinrichtung = false)
{
    public bool GiltFuer(Eckdaten e) => !NurBeiWeiteremWechselrichter || e.WeitererWechselrichter;
}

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

// art «wie-regel»: gleicher Wert, Status und Quelle wie die genannte Regel.
// Ist die verweisende Regel selbst offen, bleibt ihr Sollwert offen.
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
