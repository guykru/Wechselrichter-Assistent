using WrAssistent.Kern;

namespace WrAssistent.Protokoll;

// Namen für Menschen. Technische Kennungen kommen nie ins PDF.
internal static class Bezeichnungen
{
    public const string Unbekannt = "Weiterer Wert";

    private static readonly Dictionary<string, string> Deutsch = new(StringComparer.Ordinal)
    {
        ["sperre"] = "Änderungssperre",
        ["batterie.kapazitaet"] = "Batteriekapazität",
        ["batterie.ladestrom"] = "Ladestrom",
        ["batterie.entladestrom"] = "Entladestrom",
        ["batterie.typ"] = "Batterietyp",
        ["batterie.aktivieren"] = "Batterie von Hand aktivieren",
        ["netzladung.aktiv"] = "Netzladung",
        ["netzladung.strom.inbetriebnahme"] = "Netzladestrom bei Inbetriebnahme",
        ["netzladung.strom.betrieb"] = "Netzladestrom im Betrieb",
        ["netzsignal"] = "Netzsignal",
        ["batterie.schwach"] = "Grenze für schwache Batterie",
        ["arbeitsmodus"] = "Arbeitsmodus",
        ["solarverkauf"] = "Solarüberschuss verkaufen",
        ["lastzuerst"] = "Haus vor Batterie",
        ["solar.max"] = "Maximale Solarleistung",
        ["nutzungszeiten.aktiv"] = "Nutzungszeiten einschalten",
        ["generator"] = "Betrieb mit Generator",
        ["nutzungszeiten.soc"] = "Untergrenze der Nutzungszeiten",
        ["nutzungszeiten.netz"] = "Netzladung je Zeitfenster",
        ["wochentage"] = "Wochentage",
        ["netzcode"] = "Netzcode",
        ["netz.phase"] = "Phasenfolge",
        ["netz.spannung"] = "Netzspannung",
        ["pf"] = "Leistungsfaktor",
        ["qu.aktiv"] = "Blindleistung nach Spannung",
        ["qu.q1"] = "Blindleistung Q1",
        ["qu.q4"] = "Blindleistung Q4",
        ["mikro-inverter"] = "Weiterer Wechselrichter",
        ["signalinsel"] = "Signalinsel-Modus",
        ["modbus.adresse"] = "Modbus-Adresse",
    };

    public static string Erklaerung(string sollwertId) => Deutsch.GetValueOrDefault(sollwertId, Unbekannt);

    /// <summary>Namen am Gerät wie «A» oder «Q1» sagen allein nichts.</summary>
    public static bool IstKurz(string feldname) => feldname.Length <= 4;

    /// <summary>Name am Gerät mit deutscher Erklärung, ohne passendes Feld nur die Erklärung.</summary>
    public static string Voll(IEnumerable<SchrittMitStand> schritte, string sollwertId)
    {
        var feld = schritte.SelectMany(s => s.Schritt.Felder).FirstOrDefault(f => f.SollwertId == sollwertId);
        var erklaerung = Erklaerung(sollwertId);
        if (feld is null)
            return erklaerung;
        return IstKurz(feld.Name) ? $"{erklaerung} ({feld.Name})" : $"{feld.Name} ({erklaerung})";
    }
}
