using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace WrAssistent.Verbindung.Tests;

public class SucheTests
{
    private static readonly Netz Hier = new(IPAddress.Parse("127.0.0.1"), 30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("192.0.2.5,ABCDEF012345,4000000001", true, 4000000001u)]
    [InlineData("192.0.2.5,ABCDEF012345,4000000001\r\n\0", true, 4000000001u)]
    [InlineData("192.0.2.5,ABCDEF012345,HF-LPB100", true, null)] // Name statt Nummer
    [InlineData("192.0.2.5,ABCDEF012345,99999999999", true, null)]
    [InlineData("WIFIKIT-214028-READ", false, null)] // eigener Rundruf
    [InlineData("a,b,4000000001", false, null)]
    [InlineData("", false, null)]
    public void Antwort_lesen(string text, bool gueltig, uint? serie)
    {
        Assert.Equal(gueltig, LoggerSuche.LiesAntwort(Encoding.ASCII.GetBytes(text), out var gelesen));
        Assert.Equal(serie, gelesen);
    }

    [Theory]
    [InlineData("192.168.1.20", 24, "192.168.1.255")]
    [InlineData("10.0.5.7", 23, "10.0.5.255")]
    [InlineData("10.0.4.7", 23, "10.0.5.255")]
    [InlineData("172.16.0.9", 30, "172.16.0.11")]
    public void Rundruf_Adresse(string ip, int praefix, string erwartet) =>
        Assert.Equal(IPAddress.Parse(erwartet), Netze.Rundruf(new Netz(IPAddress.Parse(ip), praefix)));

    [Fact]
    public void Adressen_ohne_Netz_Rundruf_und_eigene()
    {
        Assert.Equal(["172.16.0.10"], Netze.Adressen(new Netz(IPAddress.Parse("172.16.0.9"), 30))
            .Select(a => a.ToString()));

        var alle = Netze.Adressen(new Netz(IPAddress.Parse("192.168.1.20"), 24));
        Assert.Equal(253, alle.Count);
        Assert.Contains(IPAddress.Parse("192.168.1.254"), alle);
        Assert.DoesNotContain(IPAddress.Parse("192.168.1.255"), alle);
    }

    [Fact]
    public void Grosses_Netz_wird_begrenzt()
    {
        var alle = Netze.Adressen(new Netz(IPAddress.Parse("10.1.2.3"), 8));
        Assert.Equal(253, alle.Count);
        Assert.All(alle, a => Assert.StartsWith("10.1.2.", a.ToString()));
    }

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("169.254.3.4", true)] // Laptop direkt am Logger
    [InlineData("127.0.0.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("::1", false)]
    public void Nur_private_Adressen(string ip, bool privat) =>
        Assert.Equal(privat, Netze.IstPrivat(IPAddress.Parse(ip)));

    [Fact]
    public async Task Oeffentliche_Adresse_wird_abgelehnt()
    {
        var suche = new LoggerSuche();
        await Assert.ThrowsAsync<ArgumentException>(() => suche.PruefeAsync(IPAddress.Parse("8.8.8.8"), Ct));
        await Assert.ThrowsAsync<ArgumentException>(
            () => suche.SucheAsync([new Netz(IPAddress.Parse("8.8.8.8"), 24)], Ct));
    }

    [Fact]
    public void Eigene_Netze_sind_privat() => Assert.All(Netze.Eigene(), n => Assert.True(Netze.IstPrivat(n.Ip)));

    // Ein VPN führt weg vom Wechselrichter. Wo ein Router steht, hängt meist auch der Logger.
    [Fact]
    public void Ohne_VPN_und_zuerst_mit_Gateway()
    {
        static Netz N(string ip) => new(IPAddress.Parse(ip), 24);

        var netze = Netze.Waehle(
        [
            new(NetworkInterfaceType.Ppp, true, [N("10.8.0.2")]),
            new(NetworkInterfaceType.Tunnel, true, [N("10.9.0.2")]),
            new(NetworkInterfaceType.Loopback, false, [N("127.0.0.1")]),
            new(NetworkInterfaceType.Ethernet, false, [N("172.20.0.1"), N("8.8.8.8")]),
            new(NetworkInterfaceType.Wireless80211, true, [N("192.168.1.5")]),
            new(NetworkInterfaceType.Ethernet, true, [N("192.168.1.5"), N("192.168.2.5")]),
        ]);

        Assert.Equal(["192.168.1.5", "192.168.2.5", "172.20.0.1"], netze.Select(n => n.Ip.ToString()));
    }

    // Findet den Logger samt Seriennummer, obwohl die Antwort im Text eine andere IP nennt.
    [Fact]
    public async Task Rundruf_findet_Logger()
    {
        using var logger = new UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
        using var solarman = Horche("127.0.0.2");
        var antworten = Task.Run(async () =>
        {
            while (true)
            {
                var frage = await logger.ReceiveAsync(Ct);
                Assert.Equal("WIFIKIT-214028-READ", Encoding.ASCII.GetString(frage.Buffer));
                await logger.SendAsync(Encoding.ASCII.GetBytes("192.0.2.5,ABCDEF012345,4000000001"),
                    frage.RemoteEndPoint, Ct);
            }
        }, Ct);
        var suche = new LoggerSuche(new Suchports(Port(logger.Client), Port(solarman.Server), FreierPort()));

        var funde = await suche.SucheAsync([Hier], Ct);

        Assert.Equal([new Fund(IPAddress.Parse("127.0.0.2"), 4_000_000_001, true, false)], funde);
        Assert.False(antworten.IsFaulted);
    }

    // Ein schlafendes WLAN-Modul öffnet den Port erst beim zweiten Versuch.
    [Fact]
    public async Task Langsamer_Logger_gilt_nicht_als_gesperrt()
    {
        var port = FreierPort();
        using var logger = new UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
        var antwort = Task.Run(async () =>
        {
            var frage = await logger.ReceiveAsync(Ct);
            await logger.SendAsync(Encoding.ASCII.GetBytes("192.0.2.5,ABCDEF012345,4000000001"), frage.RemoteEndPoint, Ct);
            await Task.Delay(1300, Ct); // Nachfrage dauert 1 s, dann kommt der erste Versuch
            var horcher = new TcpListener(IPAddress.Parse("127.0.0.2"), port);
            horcher.Start();
            return horcher;
        }, Ct);
        var suche = new LoggerSuche(new Suchports(Port(logger.Client), port, FreierPort()));

        var fund = await suche.PruefeAsync(IPAddress.Parse("127.0.0.2"), Ct);

        (await antwort).Dispose();
        Assert.Equal(new Fund(IPAddress.Parse("127.0.0.2"), 4_000_000_001, true, false), fund);
    }

    [Fact]
    public async Task Portsuche_findet_Geraet_ohne_Rundruf()
    {
        using var modbus = Horche("127.0.0.2");
        var suche = new LoggerSuche(new Suchports(FreierPort(), FreierPort(), Port(modbus.Server)));

        var funde = await suche.SucheAsync([Hier], Ct);

        Assert.Equal([new Fund(IPAddress.Parse("127.0.0.2"), null, false, true)], funde);
        Assert.Equal(funde[0], await suche.PruefeAsync(IPAddress.Parse("127.0.0.2"), Ct));
    }

    [Fact]
    public async Task Nichts_gefunden()
    {
        var suche = new LoggerSuche(new Suchports(FreierPort(), FreierPort(), FreierPort()));
        var uhr = Stopwatch.StartNew();

        Assert.Empty(await suche.SucheAsync([Hier], Ct));
        Assert.Empty(await suche.SucheAsync([], Ct));
        Assert.Null(await suche.PruefeAsync(IPAddress.Parse("127.0.0.2"), Ct));
        Assert.True(uhr.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task Abbrechen()
    {
        using var abbruch = new CancellationTokenSource();
        await abbruch.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new LoggerSuche().SucheAsync([Hier], abbruch.Token));
    }

    private static TcpListener Horche(string ip)
    {
        var horcher = new TcpListener(IPAddress.Parse(ip), 0);
        horcher.Start();
        return horcher;
    }

    private static int Port(Socket socket) => ((IPEndPoint)socket.LocalEndPoint!).Port;

    private static int FreierPort()
    {
        using var horcher = Horche("127.0.0.1");
        return Port(horcher.Server);
    }
}
