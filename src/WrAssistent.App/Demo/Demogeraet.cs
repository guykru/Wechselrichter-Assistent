using System.Globalization;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;
using WrAssistent.Verbindung;

namespace WrAssistent.App.Demo;

/// <summary>
/// Ein erfundener Wechselrichter im Arbeitsspeicher, passend zu einer Anlage. Seine Einstellungen kommen aus den
/// Regeln. Wo sie offen sind, meldet er keinen Wert. Die Messwerte sind ausgedacht. Register und Einheiten sind
/// dieselben, die auch der <see cref="Ausleser"/> deutet.
/// </summary>
internal sealed class Demogeraet : IRegisterLeser
{
    /// <summary>Womit die Seriennummern der Beispiele beginnen, damit niemand sie für echt hält.</summary>
    public const string Seriennummer = "TEST000001";

    /// <summary>Die Firmware, wie sie aus den Registern unten entsteht.</summary>
    public const string Main = "2005-1128-0000";

    public const string Hmi = "1001-C047";

    /// <summary>Was an einer bestehenden Anlage der Demo falsch eingestellt ist, damit die Prüfung etwas findet.</summary>
    public static readonly IReadOnlyDictionary<string, string> Abweichungen = new Dictionary<string, string>
    {
        ["batterie.schwach"] = "20",
        ["arbeitsmodus"] = "Zero Export To Load",
        ["netzladung.aktiv"] = "aus",
    };

    private const ushort KeinWert = 0xFFFF;

    private readonly TimeProvider _uhr;
    private readonly Modell _modell;
    private readonly bool _hochvolt;
    private readonly Dictionary<ushort, ushort> _fest = [];

    public Demogeraet(IHerstellerModul modul, Eckdaten eckdaten, Anlagenart art, string seriennummer, TimeProvider uhr)
    {
        _uhr = uhr;
        // Ohne bekanntes Modell meldet sich das erste der Regeln, damit man die Suche auch dann ausprobieren kann.
        _modell = modul.Modelle.FirstOrDefault(m => m.Id == eckdaten.ModellId) ?? modul.Modelle[0];
        _hochvolt = _modell.Art == Batterieart.Hochvolt;
        var soll = Auswahl.Berechne(modul, eckdaten with { ModellId = _modell.Id }).Werte
            .Where(w => w.Wert is not null).ToDictionary(w => w.Id, w => w.Wert!);
        if (art == Anlagenart.Bestand)
        {
            foreach (var (id, wert) in Abweichungen)
            {
                soll[id] = wert;
            }
        }

        SetzeKennung(seriennummer);
        foreach (var eintrag in Registerkarte.Eingebettet.Register)
        {
            var roh = soll.TryGetValue(eintrag.Id, out var wert) ? Rohwert(eintrag, wert) : KeinWert;
            Setze(eintrag.Start, [.. Enumerable.Repeat(roh, eintrag.Anzahl)]);
        }

        SetzeBetrieb(soll);
    }

    public Task<ushort[]> LiesAsync(ushort start, ushort anzahl, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var register = new Dictionary<ushort, ushort>(_fest);
        Miss(register);
        return Task.FromResult(Enumerable.Range(start, anzahl)
            .Select(a => register.GetValueOrDefault((ushort)a)).ToArray());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private void SetzeKennung(string seriennummer)
    {
        var leistung = (uint)(_modell.LeistungKw * 10_000);
        _fest[0] = (ushort)(_hochvolt ? 0x0600 : 0x0500);
        _fest[2] = 0x0105;
        var serie = seriennummer.Length == 10 && seriennummer.All(char.IsAsciiLetterOrDigit) ? seriennummer : Seriennummer;
        Setze(3, [.. serie.Chunk(2).Select(z => (ushort)((z[0] << 8) | z[1]))]);
        Setze(14, 0x2005, 0x1128, 0, 0x1001, 0xC047);
        Setze(20, (ushort)leistung, (ushort)(leistung >> 16));
        _fest[22] = (ushort)(_hochvolt ? 0x0403 : 0x0203);
    }

    // Zustand, Zähler, Batterie und Netz an einem erfundenen sonnigen Mittag.
    private void SetzeBetrieb(Dictionary<string, string> soll)
    {
        var volt = (ushort)(_hochvolt ? 4096 : 5312);
        var ladestrom = Zahl("batterie.ladestrom");
        Setze(210, volt, 0, ladestrom, Zahl("batterie.entladestrom"));
        _fest[500] = 2;
        Setze(514, 80, 75, 20000, 0, 19000, 0, 21, 99, 10000);
        Setze(524, 0, 1, 182, 33229, 1, 314);
        Setze(534, 57920, 1);
        Setze(540, 1520, 1415);
        Setze(551, 1, 0b0101);
        Setze(586, 1215, volt, 62);
        _fest[592] = Zahl("batterie.kapazitaet");
        Setze(598, 2310, 2320, 2295);
        _fest[609] = 5001;

        ushort Zahl(string id) => soll.TryGetValue(id, out var wert) ? ushort.Parse(wert, CultureInfo.InvariantCulture) : KeinWert;
    }

    // Die Leistungen schwanken alle fünf Sekunden ein wenig, im Verhältnis zur Nennleistung.
    private void Miss(Dictionary<ushort, ushort> register)
    {
        var jetzt = _uhr.GetLocalNow();
        var welle = Math.Sin(jetzt.ToUnixTimeSeconds() / 5);
        var faktor = _hochvolt ? 10 : 1;
        var nenn = (double)_modell.LeistungKw * 1000;

        // Was die Register nicht genau aufnehmen können, darf in der Bilanz nicht fehlen.
        var eingaenge = _hochvolt ? 4 : 2;
        var jeEingang = (int)(nenn * (0.5 + (0.03 * welle)) / eingaenge / faktor);
        var solar = jeEingang * eingaenge * faktor;
        var laden = (int)(nenn * 0.17 / faktor);
        var haus = (int)(nenn * (0.22 - (0.02 * welle)));
        var abgabe = solar - (laden * faktor);

        Setze(62, (ushort)(((jetzt.Year - 2000) << 8) | jetzt.Month), (ushort)((jetzt.Day << 8) | jetzt.Hour),
            (ushort)((jetzt.Minute << 8) | jetzt.Second));
        register[590] = Vorzeichen(-laden);
        register[591] = Vorzeichen((int)(-laden * faktor * 100.0 / (_hochvolt ? 409.6 : 53.12)));
        for (var i = 0; i < eingaenge; i++)
        {
            var volt = 650 - (10 * i);
            register[(ushort)(672 + i)] = (ushort)jeEingang;
            register[(ushort)(676 + (2 * i))] = (ushort)(volt * 10);
            register[(ushort)(677 + (2 * i))] = (ushort)(jeEingang * faktor * 10 / volt);
        }

        Doppelwort(625, 690, haus - abgabe);
        Doppelwort(636, 694, abgabe);
        Doppelwort(653, 659, haus);

        void Setze(ushort start, params ushort[] werte)
        {
            for (var i = 0; i < werte.Length; i++)
            {
                register[(ushort)(start + i)] = werte[i];
            }
        }

        void Doppelwort(ushort tief, ushort hoch, int watt) =>
            (register[tief], register[hoch]) = (unchecked((ushort)watt), unchecked((ushort)(watt >> 16)));
    }

    private static ushort Vorzeichen(int wert) => unchecked((ushort)(short)wert);

    // Der Rückweg zur Deutung im Istwertleser. Was das Register nicht aufnehmen kann, fehlt.
    private ushort Rohwert(Registereintrag eintrag, string wert)
    {
        switch (eintrag.Deutung)
        {
            case Deutung.Bits:
                return wert == "alle ein" ? eintrag.Maske : (ushort)0;
            case Deutung.Auswahl:
                return eintrag.Auswahl!.FirstOrDefault(a => a.Value == wert).Key is { } schluessel
                    ? ushort.Parse(schluessel, CultureInfo.InvariantCulture) : KeinWert;
            default:
                var roh = decimal.Parse(wert, CultureInfo.InvariantCulture)
                    / (_hochvolt && eintrag.Deutung == Deutung.Zahl ? eintrag.FaktorHochvolt : 1);
                return roh is >= 0 and < KeinWert && roh == Math.Floor(roh) ? (ushort)roh : KeinWert;
        }
    }

    private void Setze(ushort start, params ushort[] werte)
    {
        for (var i = 0; i < werte.Length; i++)
        {
            _fest[(ushort)(start + i)] = werte[i];
        }
    }
}
