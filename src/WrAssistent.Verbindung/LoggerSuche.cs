using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace WrAssistent.Verbindung;

// Sind beide Ports zu, hat der Logger geantwortet, lässt aber keinen lokalen Zugriff zu.
public sealed record Fund(IPAddress Ip, uint? LoggerSerie, bool Port8899, bool Port502);

// Die Ports sind nur für Tests einstellbar.
public sealed record Suchports(int Rundruf = 48899, int Solarman = SolarmanLeser.StandardPort,
    int ModbusTcp = ModbusTcpLeser.StandardPort);

// Findet Datenlogger im eigenen Netz. Rundruf nach pysolarmanv5, danach eine Suche nach offenen Ports,
// weil neuere Logger auf den Rundruf nicht antworten müssen.
public sealed class LoggerSuche(Suchports? ports = null)
{
    private const int GleichzeitigePruefungen = 128;

    private static readonly byte[] Frage = "WIFIKIT-214028-READ"u8.ToArray();
    private static readonly TimeSpan RundrufDauer = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan NachfrageDauer = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PortFrist = TimeSpan.FromSeconds(1);

    // Ein schlafendes WLAN-Modul verpasst den ersten Versuch.
    private static readonly TimeSpan Nachsicht = TimeSpan.FromSeconds(4);

    private readonly Suchports _ports = ports ?? new Suchports();

    public async Task<IReadOnlyList<Fund>> SucheAsync(IReadOnlyList<Netz> netze, CancellationToken ct)
    {
        foreach (var netz in netze)
        {
            VerlangePrivat(netz.Ip);
        }

        ct.ThrowIfCancellationRequested();
        var antworten = new ConcurrentDictionary<IPAddress, uint?>();
        await Task.WhenAll(netze.Select(n => FrageAsync(n.Ip, Netze.Rundruf(n), RundrufDauer, antworten, ct)));

        var adressen = netze.SelectMany(Netze.Adressen).Concat(antworten.Keys).Distinct();
        var funde = new ConcurrentBag<Fund>();
        var optionen = new ParallelOptions
        {
            CancellationToken = ct,
            MaxDegreeOfParallelism = GleichzeitigePruefungen,
        };
        await Parallel.ForEachAsync(adressen, optionen, async (ip, abbruch) =>
        {
            if (await PruefePortsAsync(ip, antworten, abbruch) is { } fund)
            {
                funde.Add(fund);
            }
        });

        return [.. funde.OrderBy(f => BitConverter.ToString(f.Ip.GetAddressBytes()), StringComparer.Ordinal)];
    }

    // Für eine Adresse, die von Hand eingegeben wurde. null heisst: dort antwortet kein Logger.
    public async Task<Fund?> PruefeAsync(IPAddress ip, CancellationToken ct)
    {
        VerlangePrivat(ip);
        var antworten = new ConcurrentDictionary<IPAddress, uint?>();
        await FrageAsync(IPAddress.Any, ip, NachfrageDauer, antworten, ct);
        return await PruefePortsAsync(ip, antworten, ct);
    }

    // Format «IP,MAC,Seriennummer». Die IP im Text wird nicht verwendet, es zählt der Absender.
    public static bool LiesAntwort(ReadOnlySpan<byte> daten, out uint? serie)
    {
        serie = null;
        var teile = Encoding.ASCII.GetString(daten).Trim('\0', '\r', '\n', ' ').Split(',');
        if (teile.Length != 3 || !IPAddress.TryParse(teile[0], out _))
        {
            return false;
        }

        if (uint.TryParse(teile[2], NumberStyles.None, CultureInfo.InvariantCulture, out var zahl))
        {
            serie = zahl;
        }

        return true;
    }

    private static void VerlangePrivat(IPAddress ip)
    {
        if (!Netze.IstPrivat(ip))
        {
            throw new ArgumentException("Gesucht wird nur im eigenen Netz.");
        }
    }

    private async Task<Fund?> PruefePortsAsync(IPAddress ip, ConcurrentDictionary<IPAddress, uint?> antworten,
        CancellationToken ct)
    {
        var offen = await OffenePortsAsync(ip, ct);
        var uhr = Stopwatch.StartNew();
        while (antworten.ContainsKey(ip) && !offen[0] && !offen[1] && uhr.Elapsed < Nachsicht)
        {
            await Task.Delay(500, ct);
            offen = await OffenePortsAsync(ip, ct);
        }

        // Manche Router leiten den Rundruf nicht weiter. Dann den Logger direkt nach der Nummer fragen.
        if (offen[0] && !antworten.ContainsKey(ip))
        {
            await FrageAsync(IPAddress.Any, ip, NachfrageDauer, antworten, ct);
        }

        var geantwortet = antworten.TryGetValue(ip, out var serie);
        return geantwortet || offen[0] || offen[1] ? new Fund(ip, serie, offen[0], offen[1]) : null;
    }

    private async Task FrageAsync(IPAddress von, IPAddress an, TimeSpan dauer,
        ConcurrentDictionary<IPAddress, uint?> antworten, CancellationToken ct)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
        frist.CancelAfter(dauer);
        try
        {
            using var udp = new UdpClient(new IPEndPoint(von, 0)) { EnableBroadcast = true };
            await udp.SendAsync(Frage, new IPEndPoint(an, _ports.Rundruf), frist.Token);
            while (true)
            {
                try
                {
                    var antwort = await udp.ReceiveAsync(frist.Token);
                    if (Netze.IstPrivat(antwort.RemoteEndPoint.Address) && LiesAntwort(antwort.Buffer, out var serie))
                    {
                        antworten[antwort.RemoteEndPoint.Address] = serie;
                    }
                }
                catch (SocketException)
                {
                    // Windows meldet hier, wenn eine Adresse die Frage zurückweist. Andere können noch antworten.
                    await Task.Delay(20, frist.Token);
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Die Zeit ist um.
        }
        catch (SocketException)
        {
            // Dieses Netz lässt keinen Rundruf zu, die Portsuche läuft trotzdem.
        }
    }

    private Task<bool[]> OffenePortsAsync(IPAddress ip, CancellationToken ct) =>
        Task.WhenAll(IstOffenAsync(ip, _ports.Solarman, ct), IstOffenAsync(ip, _ports.ModbusTcp, ct));

    private static async Task<bool> IstOffenAsync(IPAddress ip, int port, CancellationToken ct)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
        frist.CancelAfter(PortFrist);
        using var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            await client.ConnectAsync(ip, port, frist.Token);
            return true;
        }
        catch (Exception e) when (e is SocketException
            || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return false;
        }
    }
}
