using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen;

// SeriennummerFehlt: Port 8899 ist offen, aber der Logger hat seine Nummer nicht genannt. Sie steht auf dem Logger.
// Gesperrt: Der Logger antwortet, lässt aber keinen lokalen Zugriff zu.
public enum Zugang { Bereit, SeriennummerFehlt, Gesperrt }

// Eine offene Verbindung zu einem erkannten Gerät. Kann nur lesen.
public sealed class Sitzung : IAsyncDisposable
{
    private static readonly TimeSpan StandardFrist = TimeSpan.FromSeconds(5);

    private readonly IRegisterLeser _leser;
    private readonly Ausleser _ausleser;

    private Sitzung(IRegisterLeser leser, Ausleser ausleser, Geraet geraet)
    {
        _leser = leser;
        _ausleser = ausleser;
        Geraet = geraet;
    }

    public Geraet Geraet { get; }

    public static Zugang Pruefe(Fund fund, uint? serieVonHand) => fund switch
    {
        { Port502: true } => Zugang.Bereit,
        { Port8899: true } => (fund.LoggerSerie ?? serieVonHand) is null ? Zugang.SeriennummerFehlt : Zugang.Bereit,
        _ => Zugang.Gesperrt,
    };

    // Modbus TCP zuerst: Es braucht keine Seriennummer, und neue Logger beantworten nur diesen Port richtig.
    public static async Task<Sitzung> OeffneAsync(Fund fund, uint? serieVonHand, byte adresse, Ausleser ausleser,
        CancellationToken ct, Suchports? ports = null, TimeSpan? frist = null)
    {
        ports ??= new Suchports();
        var dauer = frist ?? StandardFrist;
        var wege = new List<Func<Task<IRegisterLeser>>>();
        if (fund.Port502)
        {
            wege.Add(async () => await ModbusTcpLeser.VerbindeAsync(fund.Ip, ports.ModbusTcp, adresse, dauer, ct));
        }

        if (fund.Port8899 && (fund.LoggerSerie ?? serieVonHand) is { } serie)
        {
            wege.Add(async () =>
                await SolarmanLeser.VerbindeAsync(fund.Ip, ports.Solarman, serie, adresse, dauer, ct));
        }

        Sitzung? unbekannt = null;
        VerbindungsFehler fehler = new("Der Logger lässt keinen lokalen Zugriff zu.");
        foreach (var weg in wege)
        {
            IRegisterLeser? leser = null;
            var behalten = false;
            try
            {
                leser = await weg();
                var sitzung = new Sitzung(leser, ausleser, await ausleser.ErkenneAsync(leser, ct));
                if (sitzung.Geraet.Art is not null)
                {
                    behalten = true;
                    if (unbekannt is not null)
                    {
                        await unbekannt.DisposeAsync();
                    }

                    return sitzung;
                }

                if (unbekannt is null)
                {
                    behalten = true;
                    unbekannt = sitzung;
                }
            }
            catch (VerbindungsFehler e)
            {
                fehler = e;
            }
            finally
            {
                if (!behalten && leser is not null)
                {
                    await leser.DisposeAsync();
                }
            }
        }

        return unbekannt ?? throw fehler;
    }

    public Task<Auslesung> LiesAsync(CancellationToken ct) => _ausleser.LiesAsync(_leser, ct);

    public Task<Livewerte> LiveAsync(CancellationToken ct) => Geraet.Art is null
        ? throw new InvalidOperationException("Bei einem unbekannten Gerät gibt es keine Live-Werte.")
        : _ausleser.LiveAsync(_leser, Geraet, ct);

    public ValueTask DisposeAsync() => _leser.DisposeAsync();
}
