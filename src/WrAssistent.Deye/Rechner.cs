using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.Deye;

// Rechnet aus den Regeln und den Eckdaten die Sollwerte. Was die Regeln nicht hergeben,
// bleibt ohne Wert und offen.
public static class Rechner
{
    private const string Ladestrom = "batterie.ladestrom";

    // Deye empfiehlt 0.5 C.
    private const decimal EmpfohleneCRate = 0.5m;

    // Alle Ströme, mit denen die Batterie geladen oder entladen wird.
    private static readonly string[] Batteriestroeme =
        [Ladestrom, "batterie.entladestrom", "netzladung.strom.inbetriebnahme", "netzladung.strom.betrieb"];

    /// <summary>
    /// Beurteilt einen Wert, den der Installateur selbst festlegt. Ein Hinweis verbietet nichts, er steht daneben.
    /// </summary>
    /// <param name="wert">Eine Zahl mit Punkt.</param>
    public static Hinweis? PruefeEingabe(Regelwerk werk, Eckdaten e, string sollwertId, string wert)
    {
        if (!Batteriestroeme.Contains(sollwertId)
            || werk.Batterien.FirstOrDefault(b => b.Id == e.BatterieId) is not { } batterie
            || !decimal.TryParse(wert, NumberStyles.Number, CultureInfo.InvariantCulture, out var strom))
        {
            return null;
        }

        var empfohlen = Empfohlen(batterie, e);
        return strom <= empfohlen ? null : new Hinweis("STROM_UEBER_EMPFEHLUNG", string.Create(
            CultureInfo.InvariantCulture,
            $"Deye empfiehlt 0.5 C, also {empfohlen:0.##} A. Eingetippt sind {strom:0.##} A."));
    }

    private static decimal Empfohlen(DeyeBatterie batterie, Eckdaten e) =>
        EmpfohleneCRate * (batterie.Art == Batterieart.Niedervolt ? e.Module : 1) * batterie.KapazitaetAh;

    public static Sollwertsatz Berechne(Regelwerk werk, Eckdaten e)
    {
        if (e.Module < 1)
        {
            throw new ArgumentException("Es braucht mindestens ein Batteriemodul.", nameof(e));
        }

        if (e.Wp < 0)
        {
            throw new ArgumentException("Die Solarleistung darf nicht negativ sein.", nameof(e));
        }

        var hinweise = new List<Hinweis>();
        if (e.Generator)
        {
            hinweise.Add(new Hinweis("GENERATOR_NICHT_ABGEDECKT",
                "Die Regeln decken den Betrieb mit Generator nicht ab."));
        }

        var modell = werk.Modelle.FirstOrDefault(m => m.Id == e.ModellId);
        if (modell is null)
        {
            hinweise.Add(new Hinweis("MODELL_UNBEKANNT",
                "Dieses Modell ist unbekannt. Es gibt keine Sollwerte."));
        }

        var batterie = werk.Batterien.FirstOrDefault(b => b.Id == e.BatterieId);
        if (batterie is null)
        {
            hinweise.Add(new Hinweis("BATTERIE_UNBEKANNT",
                "Diese Batterie ist unbekannt. Es gibt keine Sollwerte."));
        }

        if (modell is not null && batterie is not null && modell.Art != batterie.Art)
        {
            hinweise.Add(new Hinweis("BATTERIE_PASST_NICHT",
                "Die Batterie passt nicht zum Modell. Es gibt keine Sollwerte."));
        }

        if (modell is null || batterie is null || modell.Art != batterie.Art)
        {
            return new Sollwertsatz(werk.Version, [], hinweise);
        }

        var regeln = werk.Regeln.ToDictionary(r => r.Id, StringComparer.Ordinal);
        List<Sollwert> Werte(bool nurEinrichtung) =>
            [.. werk.Regeln.Where(r => r.NurEinrichtung == nurEinrichtung && r.GiltFuer(e))
                .Select(r => Auswerten(r, regeln, modell, batterie, e))];
        var werte = Werte(nurEinrichtung: false);
        PruefeHinweise(werte, batterie, e, hinweise);
        return new Sollwertsatz(werk.Version, werte, hinweise)
        {
            NurEinrichtung = Werte(nurEinrichtung: true),
            Eckdaten = e,
        };
    }

    // cRate × Kapazität, abgerundet auf ganze Ampere, höchstens die Gerätegrenze.
    // Noch nicht mit den Sollwerten verbunden: Die Formel für die offenen Fälle fehlt.
    public static int StromNachFormel(decimal cRate, int kapazitaetAh, int geraeteMaxA)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kapazitaetAh);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(geraeteMaxA);

        // Ab dieser cRate greift die Grenze sicher. So läuft das Produkt nicht über.
        return cRate >= geraeteMaxA
            ? geraeteMaxA
            : (int)Math.Min(Math.Floor(cRate * kapazitaetAh), geraeteMaxA);
    }

    private static Sollwert Auswerten(Regel regel, Dictionary<string, Regel> regeln,
        DeyeModell modell, DeyeBatterie batterie, Eckdaten e)
    {
        var wert = regel.Wert is NachBatterieart n
            ? modell.Art == Batterieart.Niedervolt ? n.Niedervolt : n.Hochvolt
            : regel.Wert;

        Sollwert Ergebnis(string? text, Quelle? quelle = null,
            RegelStatus status = RegelStatus.Bestaetigt, string? formel = null) =>
            new(regel.Id, text, regel.Einheit,
                text is null || regel.Status == RegelStatus.Offen ? RegelStatus.Offen : status,
                quelle ?? regel.Quelle, formel);

        switch (wert)
        {
            case Festwert f:
                return Ergebnis(f.Text);

            case ModuleMalAh:
                // Eine unbestätigte Kapazität nennt die Quelle der Batterie, nicht die der Regel.
                return Ergebnis(Zahl((long)e.Module * batterie.KapazitaetAh),
                    batterie.Status == RegelStatus.Offen ? batterie.Quelle : null,
                    batterie.Status,
                    $"{Zahl(e.Module)} × {Zahl(batterie.KapazitaetAh)} Ah");

            case WpAusEckdaten:
                return Ergebnis(Zahl(e.Wp), formel: "Wp aus den Eckdaten");

            case Stromtabelle tabelle:
                int? module = modell.Art == Batterieart.Niedervolt ? e.Module : null;
                var strom = tabelle.Eintraege.FirstOrDefault(x => x.ModellId == modell.Id
                    && x.BatterieId == batterie.Id && x.Module == module);
                return strom is null
                    ? Ergebnis(null)
                    : Ergebnis(Zahl(strom.Ampere), strom.Quelle,
                        batterie.Status == RegelStatus.Offen ? RegelStatus.Offen : strom.Status);

            case CosPhiTabelle tabelle:
                var cosPhi = tabelle.Eintraege.FirstOrDefault(x => x.CosPhi == e.CosPhi);
                return cosPhi is null
                    ? Ergebnis(null)
                    : Ergebnis(cosPhi.Wert, cosPhi.Quelle, cosPhi.Status);

            case WieRegel verweis:
                // Der Regelleser lehnt unbekannte Ziele und Kreise ab.
                var ziel = Auswerten(regeln[verweis.RegelId], regeln, modell, batterie, e);
                return Ergebnis(ziel.Wert, ziel.Quelle, ziel.Status, ziel.Formel);

            default:
                throw new RegelFehler(regel.Id, "Diese Art kann der Rechner nicht auswerten.");
        }
    }

    private static void PruefeHinweise(List<Sollwert> werte, DeyeBatterie batterie, Eckdaten e,
        List<Hinweis> hinweise)
    {
        var strom = werte.FirstOrDefault(w => w.Id == Ladestrom);
        if (strom is { Wert: null })
        {
            hinweise.Add(new Hinweis("LADESTROM_OFFEN",
                "Für diese Anlage ist kein Ladestrom festgelegt. " +
                "Lade- und Entladestrom sowie offene Netzladeströme bitte von Hand eintippen."));
        }
        else if (strom is not null)
        {
            var empfohlen = Empfohlen(batterie, e);
            if (int.Parse(strom.Wert!, CultureInfo.InvariantCulture) > empfohlen)
            {
                hinweise.Add(new Hinweis("STROM_UEBER_EMPFEHLUNG", string.Create(
                    CultureInfo.InvariantCulture,
                    $"Deye empfiehlt 0.5 C, also {empfohlen:0.##} A. Vorgesehen sind {strom.Wert} A ({strom.Quelle.Dokument} {strom.Quelle.Stelle}).")));
            }
        }

        if (!e.Generator && werte.Any(w => w is { Id: "netzsignal", Wert: "ein" }))
        {
            hinweise.Add(new Hinweis("NETZSIGNAL_OHNE_GENERATOR",
                "Laut Deye-Handbuch steuert Grid Signal einen Generator. Antwort 14 sagt ein."));
        }
    }

    private static string Zahl(long zahl) => zahl.ToString(CultureInfo.InvariantCulture);
}
