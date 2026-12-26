namespace WrAssistent.Kern;

public interface IHerstellerModul
{
    string Regelversion { get; }

    IReadOnlyList<Modell> Modelle { get; }

    IReadOnlyList<Batterietyp> Batterien { get; }

    Sollwertsatz Berechne(Eckdaten e);

    IReadOnlyList<Schritt> Schritte(Eckdaten e);

    Pruefergebnis Pruefe(Eckdaten e, IReadOnlyDictionary<string, string> ist);
}
