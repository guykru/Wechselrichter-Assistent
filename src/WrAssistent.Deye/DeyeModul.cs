using WrAssistent.Kern;

namespace WrAssistent.Deye;

public sealed class DeyeModul(Regelwerk werk) : IHerstellerModul
{
    public DeyeModul()
        : this(Regelleser.LadeEingebettet())
    {
    }

    private readonly IReadOnlyList<Schrittvorlage> _schritte = Schrittleser.LadeEingebettet(werk);

    private readonly IReadOnlyList<Pruefregel> _pruefungen = Pruefleser.LadeEingebettet(werk);

    public string Regelversion => werk.Version;

    public IReadOnlyList<Modell> Modelle => werk.Modelle;

    public IReadOnlyList<Batterietyp> Batterien => werk.Batterien;

    public Sollwertsatz Berechne(Eckdaten e) => Rechner.Berechne(werk, e);

    public Hinweis? PruefeEingabe(Eckdaten e, string sollwertId, string wert) =>
        Rechner.PruefeEingabe(werk, e, sollwertId, wert);

    public IReadOnlyList<Schritt> Schritte(Eckdaten e) => Deye.Schritte.Fuer(werk, _schritte, e);

    public Pruefergebnis Pruefe(Eckdaten e, IReadOnlyDictionary<string, string> ist) =>
        Pruefer.Pruefe(werk, _pruefungen, _schritte, e, ist);
}
