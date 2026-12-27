using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen;

// SeriennummerFehlt: Port 8899 ist offen, aber der Logger hat seine Nummer nicht genannt. Sie steht auf dem Logger.
// Gesperrt: Der Logger antwortet, lässt aber keinen lokalen Zugriff zu.
public enum Zugang { Bereit, SeriennummerFehlt, Gesperrt }

// Eine offene Verbindung zu einem erkannten Gerät. Kann nur lesen. Schreiben kann allein WrAssistent.DeyeSchreiben,
// darum sieht nur dieses Projekt die Verbindung dahinter.
public sealed class Sitzung : IAsyncDisposable
{
    private static readonly TimeSpan StandardFrist = TimeSpan.FromSeconds(5);

    private readonly IRegisterLeser _leser;
    private readonly Ausleser _ausleser;
    private readonly string? _modellVonHand;

    private Sitzung(IRegisterLeser leser, Ausleser ausleser, Geraet geraet, string? modellVonHand = null)
    {
        _modellVonHand = modellVonHand;
        _leser = leser;
        _ausleser = ausleser;
        Geraet = geraet;
    }

    public Geraet Geraet { get; }

    // Schreiben geht nur über eine echte Verbindung, nie an ein simuliertes Gerät.
    internal TcpLeser Leser => _leser as TcpLeser
        ?? throw new InvalidOperationException("Ein simuliertes Gerät lässt sich nur lesen.");

    /// <summary>Eine Sitzung ohne Netz, für das simulierte Gerät des Demo-Modus. Sie schliesst den Leser.</summary>
    public static async Task<Sitzung> SimuliereAsync(IRegisterLeser leser, Ausleser ausleser, CancellationToken ct) =>
        new(leser, ausleser, await ausleser.ErkenneAsync(leser, ct));

    public static Zugang Pruefe(Fund fund, Verbindungsangaben angaben) => angaben.Ergaenze(fund) switch
    {
        { Port502: true } => Zugang.Bereit,
        { Port8899: true } f => f.LoggerSerie is null ? Zugang.SeriennummerFehlt : Zugang.Bereit,
        _ => Zugang.Gesperrt,
    };

    // Modbus TCP zuerst: Es braucht keine Seriennummer, und neue Logger beantworten nur diesen Port richtig.
    public static async Task<Sitzung> OeffneAsync(Fund fund, Verbindungsangaben angaben, Ausleser ausleser,
        CancellationToken ct, Suchports? ports = null, TimeSpan? frist = null)
    {
        fund = angaben.Ergaenze(fund)!;
        ports ??= new Suchports();
        var dauer = frist ?? StandardFrist;
        var adresse = angaben.ModbusAdresse;
        var serie = fund.LoggerSerie;
        Sitzung? unbekannt = null;
        VerbindungsFehler? fehler = null;
        try
        {
            if (fund.Port502 && await VersucheAsync(async () =>
                await ModbusTcpLeser.VerbindeAsync(fund.Ip, ports.ModbusTcp, adresse, dauer, ct)) is { } modbus)
            {
                return modbus;
            }

            if (fund.Port8899 && serie is { } nummer && await VersucheAsync(async () =>
                await SolarmanLeser.VerbindeAsync(fund.Ip, ports.Solarman, nummer, adresse, dauer, ct)) is { } solarman)
            {
                return solarman;
            }

            // Ein Deye in einer anderen Leistungsklasse: anzeigen, aber nichts deuten.
            var ergebnis = unbekannt;
            if (ergebnis is { Geraet.Art: null } or null)
            {
                if (fund.Port8899 && serie is null)
                {
                    throw new SeriennummerFehlt();
                }

                if (fehler is not null || ergebnis is null)
                {
                    throw fehler ?? new VerbindungsFehler("Der Logger lässt keinen lokalen Zugriff zu.");
                }
            }

            // Erst jetzt zählt das von Hand gewählte Modell, damit es kein Gerät verdeckt, das sich selbst meldet.
            if (angaben.ModellId is { } modell)
            {
                var geraet = await ausleser.ErkenneAsync(ergebnis._leser, ct, modell);
                ergebnis = new Sitzung(ergebnis._leser, ausleser, geraet, modell);
            }

            unbekannt = null;
            return ergebnis;
        }
        finally
        {
            if (unbekannt is not null)
            {
                await unbekannt.DisposeAsync();
            }
        }

        // Liefert nur ein Gerät, dessen Typ und Leistung zu einem unterstützten Modell passen.
        async Task<Sitzung?> VersucheAsync(Func<Task<TcpLeser>> verbinde)
        {
            TcpLeser? leser = null;
            try
            {
                leser = await verbinde();
                var sitzung = new Sitzung(leser, ausleser, await ausleser.ErkenneAsync(leser, ct));
                if (sitzung.Geraet.ModellId is null && unbekannt is not null)
                {
                    return null;
                }

                leser = null;
                if (sitzung.Geraet.ModellId is not null)
                {
                    return sitzung;
                }

                unbekannt = sitzung;
                return null;
            }
            catch (VerbindungsFehler e)
            {
                fehler = e;
                return null;
            }
            finally
            {
                if (leser is not null)
                {
                    await leser.DisposeAsync();
                }
            }
        }
    }

    public Task<Auslesung> LiesAsync(CancellationToken ct) => _ausleser.LiesAsync(_leser, ct, _modellVonHand);

    public Task<Livewerte> LiveAsync(CancellationToken ct) => Geraet.ModellId is null
        ? throw new InvalidOperationException("Bei einem unbekannten Gerät gibt es keine Live-Werte.")
        : _ausleser.LiveAsync(_leser, Geraet, ct);

    public Task<Geraeteinfo> InfoAsync(CancellationToken ct) => Geraet.ModellId is null
        ? throw new InvalidOperationException("Bei einem unbekannten Gerät wird nichts gedeutet.")
        : _ausleser.InfoAsync(_leser, Geraet, ct);

    public ValueTask DisposeAsync() => _leser.DisposeAsync();
}
