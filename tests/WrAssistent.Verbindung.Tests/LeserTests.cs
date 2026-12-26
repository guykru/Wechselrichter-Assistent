using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using WrAssistent.Attrappe;

namespace WrAssistent.Verbindung.Tests;

public class LeserTests
{
    private static readonly Dictionary<ushort, ushort> Register = new() { [98] = 1, [99] = 0x1234, [100] = 65535 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<IRegisterLeser> Verbinde(bool solarman, int port, int fristMs = 3000)
    {
        var frist = TimeSpan.FromMilliseconds(fristMs);
        return solarman
            ? await SolarmanLeser.VerbindeAsync(IPAddress.Loopback, port, DeyeAttrappe.Serie, 1, frist, Ct)
            : await ModbusTcpLeser.VerbindeAsync(IPAddress.Loopback, port, 1, frist, Ct);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lesen_mehrmals_hintereinander(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register);
        await using var leser = await Verbinde(solarman, geraet.Port);

        for (var i = 0; i < 300; i++)
        {
            Assert.Equal([1, 0x1234, 65535], await leser.LiesAsync(98, 3, Ct));
        }

        Assert.All(geraet.Anfragen, a => Assert.Equal(3, a[0]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Antwort_in_Stuecken(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register)
        {
            Sende = a => [a[..3], a[3..9], a[9..]],
        };
        await using var leser = await Verbinde(solarman, geraet.Port);

        Assert.Equal([1, 0x1234, 65535], await leser.LiesAsync(98, 3, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Geraetefehler_wird_gemeldet(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register);
        geraet.Gesperrt.Add(98);
        await using var leser = await Verbinde(solarman, geraet.Port);

        var fehler = await Assert.ThrowsAsync<GeraeteFehler>(() => leser.LiesAsync(98, 3, Ct));
        Assert.Equal(2, fehler.Code);
        Assert.Equal([0x1234], await leser.LiesAsync(99, 1, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keine_Antwort_endet_nach_Frist(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register) { Sende = _ => [] };
        await using var leser = await Verbinde(solarman, geraet.Port, 300);
        var uhr = Stopwatch.StartNew();

        await Assert.ThrowsAsync<VerbindungsFehler>(() => leser.LiesAsync(98, 3, Ct));
        Assert.InRange(uhr.ElapsedMilliseconds, 200, 5000);
    }

    // Ein Gerät, das nur Lebenszeichen schickt, darf die Frist nicht verlängern.
    [Fact]
    public async Task Dauernde_Lebenszeichen_verlaengern_die_Frist_nicht()
    {
        var zeichen = DeyeAttrappe.SolarmanAntwort([1, 2, 3], 9, DeyeAttrappe.Serie, 0x4710);
        await using var geraet = new DeyeAttrappe(true, Register)
        {
            Sende = _ => [.. Enumerable.Repeat(zeichen, 500)],
        };
        await using var leser = await Verbinde(true, geraet.Port, 400);
        var uhr = Stopwatch.StartNew();

        await Assert.ThrowsAsync<VerbindungsFehler>(() => leser.LiesAsync(98, 3, Ct));
        Assert.InRange(uhr.ElapsedMilliseconds, 200, 3000);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verbindung_bricht_ab(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register) { Sende = a => [a[..5], null] };
        await using var leser = await Verbinde(solarman, geraet.Port);

        await Assert.ThrowsAsync<VerbindungsFehler>(() => leser.LiesAsync(98, 3, Ct));
    }

    // Nach einer verpassten Antwort käme die alte Antwort zur neuen Frage.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Alte_Antwort_wird_uebersprungen(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register)
        {
            Sende = a =>
            {
                var alt = (byte[])a.Clone();
                if (solarman)
                {
                    alt[5]--;
                    alt[^2]--;
                }
                else
                {
                    alt[1]--;
                    alt[^1] ^= 0xFF;
                }

                return [[.. alt, .. a]];
            },
        };
        await using var leser = await Verbinde(solarman, geraet.Port);

        Assert.Equal([1, 0x1234, 65535], await leser.LiesAsync(98, 3, Ct));
    }

    [Fact]
    public async Task Lebenszeichen_wird_uebersprungen()
    {
        await using var geraet = new DeyeAttrappe(true, Register)
        {
            Sende = a => [[.. DeyeAttrappe.SolarmanAntwort([1, 2, 3], a[5], DeyeAttrappe.Serie, 0x4710), .. a]],
        };
        await using var leser = await Verbinde(true, geraet.Port);

        Assert.Equal([1, 0x1234, 65535], await leser.LiesAsync(98, 3, Ct));
    }

    [Theory]
    [InlineData(-2)] // Summe
    [InlineData(-1)] // Ende
    [InlineData(7)]  // Seriennummer
    public async Task Beschaedigter_Solarman_Rahmen(int stelle)
    {
        await using var geraet = new DeyeAttrappe(true, Register)
        {
            Sende = a =>
            {
                var kaputt = (byte[])a.Clone();
                kaputt[stelle < 0 ? a.Length + stelle : stelle] ^= 1;
                return [kaputt];
            },
        };
        await using var leser = await Verbinde(true, geraet.Port, 500);

        await Assert.ThrowsAsync<VerbindungsFehler>(() => leser.LiesAsync(98, 3, Ct));
    }

    [Fact]
    public async Task Solarman_Anfrage_Byte_fuer_Byte()
    {
        using var horcher = new TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        var port = ((IPEndPoint)horcher.LocalEndpoint).Port;
        var annahme = horcher.AcceptTcpClientAsync(Ct).AsTask();
        await using var leser = await SolarmanLeser.VerbindeAsync(IPAddress.Loopback, port, 0x01020304, 1,
            TimeSpan.FromMilliseconds(300), Ct);
        using var client = await annahme;

        var lesen = leser.LiesAsync(0, 10, Ct);
        var rahmen = new byte[36];
        await client.GetStream().ReadExactlyAsync(rahmen, Ct);
        await Assert.ThrowsAsync<VerbindungsFehler>(() => lesen);

        Assert.Equal("A517001045", Convert.ToHexString(rahmen[..5]));
        Assert.Equal(0x01020304u, BinaryPrimitives.ReadUInt32LittleEndian(rahmen.AsSpan(7)));
        Assert.Equal("02" + new string('0', 28) + "01030000000AC5CD", Convert.ToHexString(rahmen[11..34]));
        Assert.Equal((byte)rahmen[1..34].Sum(b => b), rahmen[34]);
        Assert.Equal(0x15, rahmen[35]);
    }

    // Wer die Ansicht «Live» verlässt, schliesst mitten in einer Anfrage.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Schliessen_waehrend_einer_Anfrage(bool solarman)
    {
        await using var geraet = new DeyeAttrappe(solarman, Register) { Sende = _ => [] };
        var leser = await Verbinde(solarman, geraet.Port, 10_000);
        var uhr = Stopwatch.StartNew();

        var lesen = leser.LiesAsync(98, 3, Ct);
        var wartend = leser.LiesAsync(98, 3, Ct);
        await Task.Delay(100, Ct);
        await leser.DisposeAsync();

        await Assert.ThrowsAsync<VerbindungsFehler>(() => lesen);
        await Assert.ThrowsAsync<VerbindungsFehler>(() => wartend);
        await Assert.ThrowsAsync<VerbindungsFehler>(() => leser.LiesAsync(98, 3, Ct));
        await leser.DisposeAsync();
        Assert.Single(geraet.Anfragen);
        Assert.True(uhr.ElapsedMilliseconds < 3000);
    }

    [Fact]
    public async Task Kein_Geraet_am_Port()
    {
        var horcher = new TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        var port = ((IPEndPoint)horcher.LocalEndpoint).Port;
        horcher.Stop();

        await Assert.ThrowsAsync<VerbindungsFehler>(() => Verbinde(false, port));
    }

    // Etappe 2 schreibt nie: Es gibt keinen Weg, einen anderen Funktionscode zu senden.
    [Fact]
    public void Verbindung_kann_nur_lesen()
    {
        var namen = typeof(IRegisterLeser).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(m => m.Name);
        Assert.DoesNotContain(namen, n => n.Contains("Schreib", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Write", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["LiesAsync"], typeof(IRegisterLeser).GetMethods().Select(m => m.Name));
        Assert.Equal(3, ModbusRahmen.RtuAnfrage(1, 0, 1)[1]);
        Assert.Equal(3, ModbusRahmen.TcpAnfrage(1, 1, 0, 1)[7]);
    }
}
