namespace WrAssistent.Kern;

public interface IHerstellerModul
{
    string Regelversion { get; }

    IReadOnlyList<Modell> Modelle { get; }

    IReadOnlyList<Batterietyp> Batterien { get; }

    Sollwertsatz Berechne(Eckdaten e);

    /// <summary>
    /// Was zu einem Wert zu sagen ist, den der Installateur selbst festlegt. Null, wenn nichts dagegen spricht.
    /// </summary>
    /// <param name="wert">Wie gespeichert, Zahlen mit Punkt.</param>
    Hinweis? PruefeEingabe(Eckdaten e, string sollwertId, string wert);

    IReadOnlyList<Schritt> Schritte(Eckdaten e);

    Pruefergebnis Pruefe(Eckdaten e, IReadOnlyDictionary<string, string> ist);
}
