using WrAssistent.Kern;

namespace WrAssistent.Deye;

public sealed class DeyeModul(Regelwerk werk) : IHerstellerModul
{
    public DeyeModul()
        : this(Regelleser.LadeEingebettet())
    {
    }

    public string Regelversion => werk.Version;

    public IReadOnlyList<Modell> Modelle => werk.Modelle;

    public IReadOnlyList<Batterietyp> Batterien => werk.Batterien;

    public Sollwertsatz Berechne(Eckdaten e) => Rechner.Berechne(werk, e);

    // Folgt in Aufgabe 4.
    public IReadOnlyList<Schritt> Schritte(Eckdaten e) => throw new NotImplementedException();

    // Folgt in Aufgabe 5.
    public Pruefergebnis Pruefe(Eckdaten e, IReadOnlyDictionary<string, string> ist) =>
        throw new NotImplementedException();
}
