using WrAssistent.Kern;

namespace WrAssistent.Deye;

public sealed class DeyeModul(Regelwerk werk) : IHerstellerModul
{
    public DeyeModul()
        : this(Regelleser.LadeEingebettet())
    {
    }

    private readonly IReadOnlyList<Schrittvorlage> _schritte = Schrittleser.LadeEingebettet(werk);

    public string Regelversion => werk.Version;

    public IReadOnlyList<Modell> Modelle => werk.Modelle;

    public IReadOnlyList<Batterietyp> Batterien => werk.Batterien;

    public Sollwertsatz Berechne(Eckdaten e) => Rechner.Berechne(werk, e);

    public IReadOnlyList<Schritt> Schritte(Eckdaten e) => Deye.Schritte.Fuer(werk, _schritte, e);

    // Folgt in Aufgabe 5.
    public Pruefergebnis Pruefe(Eckdaten e, IReadOnlyDictionary<string, string> ist) =>
        throw new NotImplementedException();
}
