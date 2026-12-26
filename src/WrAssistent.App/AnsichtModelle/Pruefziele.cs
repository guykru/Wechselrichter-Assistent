using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Stellt aus den Einrichtungsschritten und Sollwerten zusammen, was die Prüfung abfragt.</summary>
public static class Pruefziele
{
    // An einer bestehenden Anlage zählt nur der Strom für den Betrieb. Bei Niedervolt ist es dasselbe Feld.
    internal const string Inbetriebnahmestrom = "netzladung.strom.inbetriebnahme";
    internal const string Betriebsstrom = "netzladung.strom.betrieb";

    /// <summary>Diese stehen zuoberst, wie im Entwurf.</summary>
    public static readonly IReadOnlyList<string> Wichtigste =
    [
        "batterie.kapazitaet", "batterie.ladestrom", "batterie.entladestrom", "batterie.schwach",
        "nutzungszeiten.soc", "signalinsel", "modbus.adresse", "netzcode",
    ];

    // Wo der Name am Gerät allein nicht sagt, was gemeint ist. Ohne Komma, weil die Namen in Aufzählungen stehen.
    private static readonly Dictionary<string, string> Namen = new(StringComparer.Ordinal)
    {
        [Betriebsstrom] = "A (Grid Charge)",
        ["nutzungszeiten.netz"] = "Grid Charge (Time Of Use)",
        ["nutzungszeiten.soc"] = "Batt (Time Of Use)",
        ["mikro-inverter"] = "Micro Inv Input",
        ["generator"] = "Betrieb mit Generator",
        ["pf"] = "PF",
    };

    private static readonly Dictionary<string, string[]> Andere = new(StringComparer.Ordinal)
    {
        ["batterie.typ"] = ["Anderer Batterietyp"],
        ["arbeitsmodus"] = ["Zero Export To Load", "Selling First"],
        ["netzcode"] = ["Anderer Netzcode"],
        // Drei Phasen kennen nur diese zwei Reihenfolgen.
        ["netz.phase"] = ["0/120/240"],
    };

    public static IReadOnlyList<(Schritt Schritt, IReadOnlyList<Pruefziel> Ziele)> Baue(
        IReadOnlyList<Schritt> schritte, Sollwertsatz satz)
    {
        var soll = satz.Werte.ToDictionary(w => w.Id, StringComparer.Ordinal);
        var bekannt = new HashSet<string>(StringComparer.Ordinal);
        var gruppen = new List<(Schritt, IReadOnlyList<Pruefziel>)>();
        foreach (var schritt in schritte)
        {
            var ziele = new List<Pruefziel>();
            foreach (var feld in schritt.Felder)
            {
                var id = feld.SollwertId == Inbetriebnahmestrom ? Betriebsstrom : feld.SollwertId;

                // Ohne Sollwert, etwa bei der Änderungssperre, gibt es nichts zu vergleichen.
                if (soll.TryGetValue(id, out var wert) && bekannt.Add(id))
                {
                    ziele.Add(Ziel(wert, Name(id, feld.Name), $"{schritt.Menue}, {schritt.Seite}"));
                }
            }

            if (ziele.Count > 0)
            {
                gruppen.Add((schritt, ziele));
            }
        }

        return gruppen;
    }

    public static string Name(string id, string amGeraet) => Namen.GetValueOrDefault(id, amGeraet);

    /// <summary>Wie man den Wert eingibt, und was zur Auswahl steht.</summary>
    public static (Eingabeart Art, IReadOnlyList<string> Auswahl) Art(Sollwert soll) => soll.Wert switch
    {
        _ when soll.Id == "modbus.adresse" => (Eingabeart.Adresse, []),
        _ when Andere.TryGetValue(soll.Id, out var andere) && soll.Wert is not null =>
            (Eingabeart.Auswahl, [soll.Wert, .. andere]),
        "ein" or "aus" => (Eingabeart.Auswahl, ["ein", "aus"]),
        "alle ein" => (Eingabeart.Auswahl, ["alle ein", "nicht alle ein"]),
        { } w when w.Contains('/') => (Eingabeart.Folge, []),
        { } w when !decimal.TryParse(w, NumberStyles.Number, CultureInfo.InvariantCulture, out _) =>
            (Eingabeart.Auswahl, [w, "anderer Wert"]),
        _ => (Eingabeart.Zahl, []),
    };

    private static Pruefziel Ziel(Sollwert soll, string name, string ort)
    {
        var (art, auswahl) = Art(soll);
        return new Pruefziel(soll.Id, name, ort, art == Eingabeart.Folge ? null : soll.Einheit, art, auswahl,
            soll.Wert is null || soll.Status == RegelStatus.Offen);
    }
}
