using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.Protokoll;

public enum Berichtsart { Einrichtung, Pruefung }

/// <param name="Nachpruefen">Seit der Bestätigung haben sich die Sollwerte geändert, sie gilt nicht mehr.</param>
public record SchrittMitStand(Schritt Schritt, Schrittstand Stand, bool Nachpruefen = false);

/// <summary>Wo die Bilddatei zu einem Foto liegt, siehe <see cref="FotoSpeicher.Pfad"/>.</summary>
public record FotoDatei(Guid FotoId, string Pfad);

/// <summary>
/// Alles, was im Bericht steht. <see cref="Modell"/> und <see cref="Batterie"/> sind null, wenn das
/// Herstellermodul sie nicht kennt.
/// </summary>
public record ProtokollDaten(Berichtsart Art, Anlage Anlage, Sollwertsatz Soll,
    IReadOnlyList<Istwert> Ist, IReadOnlyList<Entscheidung> Entscheidungen,
    IReadOnlyList<Foto> Fotos, DateTimeOffset Erstellt,
    IReadOnlyList<SchrittMitStand> Schritte, string Bemerkung, IReadOnlyList<string> NichtGeprueft,
    IReadOnlyList<Vorschlag> Vorschlaege, Modell? Modell, Batterietyp? Batterie,
    IReadOnlyList<FotoDatei> FotoDateien)
{
    /// <summary>Was die App am Gerät geändert hat, in beliebiger Reihenfolge.</summary>
    public IReadOnlyList<Aenderung> Aenderungen { get; init; } = [];

    /// <summary>Aus dem Demo-Modus: Jede Seite und der Dateiname tragen «DEMO».</summary>
    public bool Demo { get; init; }
}
