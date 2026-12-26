using System.Net;
using System.Net.Sockets;
using WrAssistent.Attrappe;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeSchreiben.Tests;

public class RegisterschreiberTests
{
    private static readonly HashSet<ushort> Erlaubt = [172, 173, 174, 175, 176, 177, 340];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<TcpLeser> Verbinde(bool solarman, int port, int fristMs = 3000)
    {
        var frist = TimeSpan.FromMilliseconds(fristMs);
        return solarman
            ? await SolarmanLeser.VerbindeAsync(IPAddress.Loopback, port, DeyeAttrappe.Serie, 1, frist, Ct)
            : await ModbusTcpLeser.VerbindeAsync(IPAddress.Loopback, port, 1, frist, Ct);
    }

    private static int Befehle(DeyeAttrappe geraet) => geraet.Anfragen.Count(a => a[0] == 0x10);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Schreibt_ueber_beide_Wege(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman);
        await using var leser = await Verbinde(solarman, geraet.Port);
        var schreiber = new Registerschreiber(leser, Erlaubt);

        await schreiber.SchreibeAsync(340, [8700], Ct);
        await schreiber.SchreibeAsync(172, [1, 3, 33, 1, 1, 1], Ct);

        Assert.Equal([8700], await leser.LiesAsync(340, 1, Ct));
        Assert.Equal([1, 3, 33, 1, 1, 1], await leser.LiesAsync(172, 6, Ct));
        Assert.Equal(2, Befehle(geraet));
    }

    // 178 ist die Sonderfunktion der Steuerplatine und nie erlaubt.
    [Fact]
    public async Task Nicht_erlaubtes_Register_auch_am_Rand()
    {
        await using var geraet = new DeyeAttrappe(false);
        await using var leser = await Verbinde(false, geraet.Port);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Registerschreiber(leser, Erlaubt).SchreibeAsync(176, [1, 1, 1], Ct));

        Assert.Empty(geraet.Anfragen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keine_Antwort(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman) { Sende = _ => [] };
        await using var leser = await Verbinde(solarman, geraet.Port, 300);

        await Assert.ThrowsAsync<SchreibenUngewiss>(() => new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], Ct));
        await Task.Delay(300, Ct);
        Assert.Equal(1, Befehle(geraet));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verbindung_bricht_nach_dem_Senden_ab(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman) { Sende = a => [a[..4], null] };
        await using var leser = await Verbinde(solarman, geraet.Port);

        await Assert.ThrowsAsync<SchreibenUngewiss>(() => new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], Ct));
        Assert.Equal(1, Befehle(geraet));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Kaputte_Antwort(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman)
        {
            Sende = a =>
            {
                a[solarman ? ^3 : ^1] ^= 0x55;
                return [a];
            },
        };
        await using var leser = await Verbinde(solarman, geraet.Port);

        await Assert.ThrowsAsync<SchreibenUngewiss>(() => new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], Ct));
        Assert.Equal(1, Befehle(geraet));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Geraet_lehnt_ab(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman);
        geraet.Gesperrt.Add(340);
        await using var leser = await Verbinde(solarman, geraet.Port);

        var fehler = await Assert.ThrowsAsync<GeraeteFehler>(() =>
            new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], Ct));
        Assert.Equal(2, fehler.Code);
    }

    [Fact]
    public async Task Verbindung_scheitert_vor_dem_Senden()
    {
        // Nach einem Fehler baut die Verbindung neu auf. Hier geht das nicht mehr.
        var geraet = new DeyeAttrappe(false) { Sende = _ => [null] };
        await using var leser = await Verbinde(false, geraet.Port);
        await Assert.ThrowsAsync<VerbindungsFehler>(() => leser.LiesAsync(340, 1, Ct));
        await geraet.DisposeAsync();

        var fehler = await Assert.ThrowsAsync<VerbindungsFehler>(() =>
            new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], Ct));

        Assert.IsNotType<SchreibenUngewiss>(fehler);
        Assert.Equal(0, Befehle(geraet));
    }

    [Fact]
    public async Task Abbruch_vor_dem_Senden()
    {
        await using var geraet = new DeyeAttrappe(false);
        await using var leser = await Verbinde(false, geraet.Port);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], new CancellationToken(true)));

        Assert.Empty(geraet.Anfragen);
    }

    [Fact]
    public async Task Abbruch_nach_dem_Senden_wartet_die_Antwort_ab()
    {
        using var abbruch = new CancellationTokenSource();
        await using var geraet = new DeyeAttrappe(false)
        {
            VorAntwort = _ =>
            {
                abbruch.Cancel();
                Thread.Sleep(150);
            },
        };
        await using var leser = await Verbinde(false, geraet.Port);

        await new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [8700], abbruch.Token);

        Assert.Equal(8700, geraet.Register[340]);
    }

    [Fact]
    public async Task Trennen_waehrend_des_Schreibens_ist_ungewiss()
    {
        TcpLeser? leser = null;
        await using var geraet = new DeyeAttrappe(false)
        {
            Sende = _ =>
            {
                var ende = leser!.DisposeAsync();
                return [];
            },
        };
        leser = await Verbinde(false, geraet.Port);

        await Assert.ThrowsAsync<SchreibenUngewiss>(() => new Registerschreiber(leser, Erlaubt).SchreibeAsync(340, [1], Ct));
    }
}
