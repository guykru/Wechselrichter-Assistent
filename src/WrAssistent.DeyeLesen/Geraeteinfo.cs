using System.Globalization;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

public sealed record Infozeile(string Name, string Wert);

public sealed record Infogruppe(string Titel, IReadOnlyList<Infozeile> Zeilen);

public sealed record Energiezeile(string Name, string Heute, string Gesamt);

/// <summary>
/// Was das Gerät über sich selbst sagt, fertig zum Anzeigen. Die Seriennummer steht nur in <see cref="Geraet"/>,
/// damit der Testbericht sie nicht versehentlich mitnimmt. Meldungen ist null, wenn sie nicht gelesen sind.
/// </summary>
public sealed record Geraeteinfo(Geraet Geraet, Betriebszustand Zustand, IReadOnlyList<Infogruppe> Gruppen,
    IReadOnlyList<Energiezeile> Energie, IReadOnlyList<Geraetemeldung>? Meldungen, DateTime? Uhr,
    IReadOnlyDictionary<ushort, ushort> Register, IReadOnlyList<string> Fehler)
{
    public const string NichtGelesen = "nicht gelesen";

    // Höchstens 16 Register am Stück. Die Uhr zuletzt, dann ist sie beim Vergleich mit dem Laptop frisch.
    internal static readonly IReadOnlyList<(ushort Start, ushort Anzahl)> Bloecke =
    [
        (0, 16), (16, 7), (500, 1), (514, 16), (534, 2), (540, 2), (551, 8), (586, 9), (598, 12), (672, 12),
        (210, 15), (62, 3),
    ];

    // Register, Einheiten und Quellen stehen in docs/plan-geraeteinfo.md. Status offen.
    public static Geraeteinfo Deute(Geraet geraet, IReadOnlyDictionary<ushort, ushort> register,
        IReadOnlyList<string> fehler)
    {
        var hochvolt = geraet.Art == Batterieart.Hochvolt;
        return new Geraeteinfo(geraet, Live.Deute(geraet, register).Zustand,
            [
                new("Gerät", Eckwerte()), new("Firmware", Firmware()), new("Zustand", Betrieb()),
                new("Batterie", Batterie()), new("Solareingänge", Solar()), new("Netz", Netz()),
            ],
            [
                Energie("Solarertrag", 529, 534), Energie("Verbrauch", 526, 527), Energie("Netzbezug", 520, 522),
                Energie("Einspeisung", 521, 524), Energie("Batterie geladen", 514, 516),
                Energie("Batterie entladen", 515, 518),
            ],
            Geraetemeldungen.Deute(register), Uhrzeit(), register, fehler);

        IReadOnlyList<Infozeile> Eckwerte() =>
        [
            new("Nennleistung", geraet.LeistungKw is { } kw ? $"{Zahl(kw, "0.#")} kW" : NichtGelesen),
            new("Batterieart", geraet.Art?.ToString() ?? NichtGelesen),
            new("Solareingänge", Eingaenge() is { } n ? $"{n} MPPT" : NichtGelesen),
            new("Phasen", Roh(22) is { } r && (r & 0xF) is >= 1 and <= 3 and var p ? $"{p}" : NichtGelesen),
        ];

        // Gleiche Schreibweise wie unter Device Info am Display.
        IReadOnlyList<Infozeile> Firmware() =>
        [
            new("MAIN", Hex(14, 15, 11)),
            new("HMI", Hex(17, 18)),
            new("Protokoll", Roh(2) is { } p ? $"{p >> 8}.{p & 0xFF}" : NichtGelesen),
        ];

        IReadOnlyList<Infozeile> Betrieb() =>
        [
            new("Wechselrichter", Roh(551) switch { 0 => "aus", 1 => "ein", _ => NichtGelesen }),
            new("Netzrelais", Relais(2)),
            new("Generatorrelais", Relais(3)),
            new("Temperatur Kühlkörper", Temperatur(541, 150)),
            new("Temperatur Leistungsteil", Temperatur(540, 150)),
        ];

        IReadOnlyList<Infozeile> Batterie()
        {
            List<Infozeile> zeilen =
            [
                new("Ladestand", Roh(588) is <= 100 and var soc ? $"{soc} %" : NichtGelesen),
                new("Spannung", Batteriespannung(587)),
            ];
            if (hochvolt)
            {
                zeilen.Add(new("Strom Anschluss 1", Batteriestrom(591)));
                zeilen.Add(new("Strom Anschluss 2", Batteriestrom(594)));
            }
            else
            {
                zeilen.Add(new("Strom", Batteriestrom(591)));
            }

            zeilen.Add(new("Temperatur", Temperatur(586, 99)));
            zeilen.Add(new("Kapazität", Mit(592, 1, "0", "Ah")));

            // Ohne BMS stehen hier nur Nullen. «0 A erlaubt» wäre dann falsch.
            if (!register.Lies(210, 8, out var bms))
            {
                zeilen.Add(new("BMS", NichtGelesen));
            }
            else if (bms.All(w => w == 0))
            {
                zeilen.Add(new("BMS", "meldet sich nicht"));
            }
            else
            {
                zeilen.Add(new("BMS: Ladespannung", Batteriespannung(210)));
                zeilen.Add(new("BMS: erlaubter Ladestrom", Mit(212, 1, "0", "A")));
                zeilen.Add(new("BMS: erlaubter Entladestrom", Mit(213, 1, "0", "A")));
                zeilen.Add(new("BMS: Alarm oder Fehler", (Roh(220), Roh(221)) switch
                {
                    (null, _) or (_, null) => NichtGelesen,
                    (0, 0) => "keiner",
                    var (alarm, stoerung) => $"Alarm {alarm}, Fehler {stoerung}",
                }));
                zeilen.Add(new("BMS: Protokoll (Lithium Mode)", Mit(223, 1, "00", "")));
            }

            return zeilen;
        }

        // Ohne Angabe des Geräts so viele Eingänge, wie seine Batterieart hat.
        IReadOnlyList<Infozeile> Solar() =>
        [
            .. Enumerable.Range(0, Eingaenge() ?? (hochvolt ? 4 : 2)).Select(i => new Infozeile($"MPPT {i + 1}",
                (Roh(672 + i), Roh(676 + (2 * i)), Roh(677 + (2 * i))) is ({ } w, { } v, { } a)
                    ? $"{w * (hochvolt ? 10 : 1)} W, {Zahl(v / 10m, "0.0")} V, {Zahl(a / 10m, "0.0")} A"
                    : NichtGelesen)),
        ];

        IReadOnlyList<Infozeile> Netz() =>
        [
            new("Spannung L1", Mit(598, 0.1m, "0.0", "V")),
            new("Spannung L2", Mit(599, 0.1m, "0.0", "V")),
            new("Spannung L3", Mit(600, 0.1m, "0.0", "V")),
            new("Frequenz", Mit(609, 0.01m, "0.00", "Hz")),
        ];

        Energiezeile Energie(string name, ushort heute, ushort gesamt) => new(name, Mit(heute, 0.1m, "#,0.0", "kWh"),
            register.Doppelwort(gesamt, (ushort)(gesamt + 1)) is { } roh and not uint.MaxValue
                ? $"{Zahl(roh / 10m, "#,0.0")} kWh"
                : NichtGelesen);

        DateTime? Uhrzeit()
        {
            if (!register.Lies(62, 3, out var w))
            {
                return null;
            }

            var text = $"{2000 + (w[0] >> 8)}-{w[0] & 0xFF}-{w[1] >> 8} {w[1] & 0xFF}:{w[2] >> 8}:{w[2] & 0xFF}";
            return DateTime.TryParseExact(text, "yyyy-M-d H:m:s", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var zeit) ? zeit : null;
        }

        // 0xFFFF steht für «gibt es nicht».
        int? Roh(int adresse) => register.TryGetValue((ushort)adresse, out var w) && w != 0xFFFF ? w : null;

        int? Eingaenge() => Roh(22) is { } r && ((r >> 8) & 0xF) is >= 1 and <= 4 and var n ? n : null;

        string Hex(params ushort[] adressen) => adressen.All(register.ContainsKey)
            ? string.Join('-', adressen.Select(a => register[a].ToString("X4", CultureInfo.InvariantCulture)))
            : NichtGelesen;

        string Relais(int bit) => Roh(552) is { } r ? (r >> bit & 1) == 1 ? "verbunden" : "getrennt" : NichtGelesen;

        // 1000 entspricht 0 °C.
        string Temperatur(ushort adresse, int hoechstens) =>
            Roh(adresse) is { } r && (r - 1000) / 10m is > -99 and var grad && grad <= hoechstens
                ? $"{Zahl(grad, "0.0")} °C"
                : NichtGelesen;

        string Batteriespannung(ushort adresse) =>
            hochvolt ? Mit(adresse, 0.1m, "0.0", "V") : Mit(adresse, 0.01m, "0.00", "V");

        // Mit Vorzeichen, darum zählt 0xFFFF hier als -0.01 A.
        string Batteriestrom(ushort adresse) => register.TryGetValue(adresse, out var r)
            ? $"{Zahl(Math.Abs((short)r / 100m), "0.0")} A{(short)r switch { > 0 => ", entlädt", < 0 => ", lädt", _ => "" }}"
            : NichtGelesen;

        string Mit(ushort adresse, decimal faktor, string format, string einheit) =>
            Roh(adresse) is { } r ? $"{Zahl(r * faktor, format)} {einheit}".TrimEnd() : NichtGelesen;
    }

    // Punkt als Dezimalzeichen, Leerschlag bei den Tausendern.
    private static string Zahl(decimal wert, string format) =>
        wert.ToString(format, CultureInfo.InvariantCulture).Replace(',', ' ');
}
