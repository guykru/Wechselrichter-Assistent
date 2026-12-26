using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

public enum Betriebszustand { Unbekannt, Bereitschaft, Selbsttest, Normal, Alarm, Fehler }

// Leistungen in Watt. null heisst: nicht gelesen oder nicht glaubwürdig.
// Batterie: positiv entlädt, negativ lädt. Netz: positiv Bezug, negativ Einspeisung.
public sealed record Livewerte(Betriebszustand Zustand, int? SolarW, int? BatterieProzent, int? BatterieW,
    int? NetzW, int? HausW, int? AbgabeW, int? AuslastungProzent);

// Quelle der Register: ha-solarman deye_p3 und deye-inverter-mqtt (sg04lp3, sg01hp3). Status offen,
// am Gerät ist noch kein Wert und kein Vorzeichen bestätigt.
public static class Live
{
    // Höher kann keine Leistung an einem Gerät bis 50 kW sein. Darüber ist ein Wort falsch gelesen.
    private const int MaxWatt = 200_000;

    // Start und Anzahl, höchstens 16 Register am Stück.
    internal static readonly IReadOnlyList<(ushort Start, ushort Anzahl)> Bloecke =
        [(500, 1), (588, 8), (653, 7), (672, 4)];

    // Netz (625, 690) und Abgabe (636, 694) liegen zu weit auseinander für eine einzige Anfrage.
    internal static readonly (ushort Start, ushort Anzahl) TiefeWorte = (625, 12);
    internal static readonly (ushort Start, ushort Anzahl) HoheWorte = (690, 5);

    public static Livewerte Deute(Geraet geraet, IReadOnlyDictionary<ushort, ushort> register)
    {
        var hochvolt = geraet.Art == Batterieart.Hochvolt;
        var faktor = hochvolt ? 10 : 1;

        int? solar = register.Lies(672, hochvolt ? 4 : 2, out var pv) && !pv.Contains((ushort)0xFFFF)
            ? pv.Sum(w => w) * faktor : null;
        int? prozent = register.TryGetValue(588, out var soc) && soc <= 100 ? soc : null;
        var batterie = Wort(590) * faktor;
        if (hochvolt)
        {
            batterie += Wort(595) * faktor; // zweiter Batterieanschluss
        }

        var abgabe = Leistung(636, 694);
        if (geraet.LeistungKw is { } nenn && Math.Abs(abgabe ?? 0) > nenn * 2000)
        {
            abgabe = null; // Mehr als das Doppelte der Nennleistung gibt kein Gerät ab.
        }

        int? auslastung = abgabe is { } w && geraet.LeistungKw is { } kw and > 0
            ? (int)Math.Round(Math.Abs(w) / (kw * 10), MidpointRounding.AwayFromZero)
            : null;

        return new Livewerte(Zustand(), solar, prozent, batterie, Anschluss(625, 690), Anschluss(653, 659),
            abgabe, auslastung);

        int? Wort(ushort adresse) => register.TryGetValue(adresse, out var roh) ? (short)roh : null;

        int? Leistung(ushort tief, ushort hoch) =>
            register.Doppelwort(tief, hoch) is { } roh && unchecked((int)roh) is >= -MaxWatt and <= MaxWatt and var watt
                ? watt
                : null;

        // Passt das hohe Wort nicht zum tiefen, werden aus -500 W rund 65 kW. Was nicht in ein Wort passt,
        // zählt darum nur bis zur Nennleistung.
        int? Anschluss(ushort tief, ushort hoch) =>
            Leistung(tief, hoch) is { } watt
                && (watt is >= short.MinValue and <= short.MaxValue || Math.Abs(watt) <= geraet.LeistungKw * 1000)
                ? watt
                : null;

        Betriebszustand Zustand() => register.TryGetValue(500, out var roh)
            ? roh switch
            {
                0 => Betriebszustand.Bereitschaft,
                1 => Betriebszustand.Selbsttest,
                2 => Betriebszustand.Normal,
                3 => Betriebszustand.Alarm,
                4 => Betriebszustand.Fehler,
                _ => Betriebszustand.Unbekannt,
            }
            : Betriebszustand.Unbekannt;
    }
}
