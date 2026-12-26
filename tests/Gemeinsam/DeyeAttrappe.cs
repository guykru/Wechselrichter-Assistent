using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace WrAssistent.Attrappe;

// Nachgebauter Logger auf 127.0.0.1. Baut die Rahmen bewusst selbst und nicht mit dem Code
// aus WrAssistent.Verbindung, sonst würden sich gleiche Fehler auf beiden Seiten aufheben.
public sealed class DeyeAttrappe : IAsyncDisposable
{
    public const uint Serie = 4_000_000_001;

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _ende = new();
    private readonly bool _solarman;
    private readonly Task _lauf;

    public DeyeAttrappe(bool solarman, IDictionary<ushort, ushort>? register = null,
        IPAddress? ip = null, int port = 0)
    {
        _listener = new TcpListener(ip ?? IPAddress.Loopback, port);
        _solarman = solarman;
        Register = new ConcurrentDictionary<ushort, ushort>(register ?? new Dictionary<ushort, ushort>());
        _listener.Start();
        _lauf = Task.Run(LaufeAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public ConcurrentDictionary<ushort, ushort> Register { get; }

    // Register, bei denen das Gerät den Fehler 2 (ungültige Adresse) meldet.
    public HashSet<ushort> Gesperrt { get; } = [];

    // Blöcke mit diesem Startregister beantwortet das Gerät gar nicht.
    public HashSet<ushort> Stumm { get; } = [];

    // Schreibbefehle auf diese Register bestätigt das Gerät, ändert aber nichts.
    public HashSet<ushort> Ignoriert { get; } = [];

    // Schreibbefehle ab diesem Startregister führt das Gerät aus, antwortet aber nicht.
    public HashSet<ushort> StummNachSchreiben { get; } = [];

    // Läuft mit dem Startregister vor beziehungsweise einmal nach dem Zusammenstellen der Antwort.
    public Action<ushort>? VorAntwort { get; set; }

    public Action? NachAntwort { get; set; }

    // Jede angekommene Modbus-Anfrage ab dem Funktionscode.
    public ConcurrentQueue<byte[]> Anfragen { get; } = [];

    // Macht aus der fertigen Antwort die Stücke, die wirklich gesendet werden. null trennt die Verbindung.
    public Func<byte[], byte[]?[]> Sende { get; set; } = antwort => [antwort];

    public static byte[] SolarmanAntwort(byte[] rtu, byte laufnummer, uint serie, ushort steuercode = 0x1510)
    {
        var rahmen = new byte[13 + 14 + rtu.Length];
        rahmen[0] = 0xA5;
        BinaryPrimitives.WriteUInt16LittleEndian(rahmen.AsSpan(1), (ushort)(14 + rtu.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(rahmen.AsSpan(3), steuercode);
        rahmen[5] = laufnummer;
        rahmen[6] = 0x77;
        BinaryPrimitives.WriteUInt32LittleEndian(rahmen.AsSpan(7), serie);
        rahmen[11] = 0x02;
        rahmen[12] = 0x01;
        rtu.CopyTo(rahmen, 25);
        var summe = 0;
        for (var i = 1; i < rahmen.Length - 2; i++)
        {
            summe += rahmen[i];
        }

        rahmen[^2] = (byte)summe;
        rahmen[^1] = 0x15;
        return rahmen;
    }

    public static byte[] Rtu(byte adresse, byte[] pdu)
    {
        byte[] ohne = [adresse, .. pdu];
        var crc = 0xFFFF;
        foreach (var b in ohne)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xA001 : crc >> 1;
            }
        }

        return [.. ohne, (byte)crc, (byte)(crc >> 8)];
    }

    public async ValueTask DisposeAsync()
    {
        await _ende.CancelAsync();
        _listener.Stop();
        await _lauf;
        _ende.Dispose();
    }

    private async Task LaufeAsync()
    {
        var verbindungen = new List<Task>();
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(_ende.Token);
                verbindungen.Add(BedieneAsync(client));
            }
        }
        // InvalidOperationException: Stop kam, bevor hier wieder auf die nächste Verbindung gewartet wurde.
        catch (Exception e) when (e is OperationCanceledException or SocketException or InvalidOperationException)
        {
        }

        await Task.WhenAll(verbindungen);
    }

    private async Task BedieneAsync(TcpClient client)
    {
        using var _ = client;
        client.NoDelay = true;
        var strom = client.GetStream();
        var kopf = new byte[_solarman ? 11 : 7];
        try
        {
            while (true)
            {
                await strom.ReadExactlyAsync(kopf, _ende.Token);
                byte[] antwort;
                if (_solarman)
                {
                    var rest = new byte[BinaryPrimitives.ReadUInt16LittleEndian(kopf.AsSpan(1)) + 2];
                    await strom.ReadExactlyAsync(rest, _ende.Token);
                    var rtu = rest[15..^2];
                    if (BinaryPrimitives.ReadUInt32LittleEndian(kopf.AsSpan(7)) != Serie)
                    {
                        continue; // Echte Logger schweigen bei falscher Seriennummer.
                    }

                    antwort = SolarmanAntwort(Rtu(rtu[0], Beantworte(rtu[1..^2])), kopf[5], Serie);
                }
                else
                {
                    var pdu = new byte[BinaryPrimitives.ReadUInt16BigEndian(kopf.AsSpan(4)) - 1];
                    await strom.ReadExactlyAsync(pdu, _ende.Token);
                    var inhalt = Beantworte(pdu);
                    antwort = [kopf[0], kopf[1], 0, 0, 0, (byte)(inhalt.Length + 1), kopf[6], .. inhalt];
                }

                var gefragt = Anfragen.Last();
                var gefragtesRegister = BinaryPrimitives.ReadUInt16BigEndian(gefragt.AsSpan(1));
                if (Stumm.Contains(gefragtesRegister)
                    || (gefragt[0] == 0x10 && StummNachSchreiben.Contains(gefragtesRegister)))
                {
                    continue;
                }

                var stuecke = Sende(antwort);
                foreach (var stueck in stuecke)
                {
                    if (stueck is null)
                    {
                        return;
                    }

                    await strom.WriteAsync(stueck, _ende.Token);
                    if (stuecke.Length > 1)
                    {
                        await Task.Delay(15, _ende.Token);
                    }
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException)
        {
        }
    }

    private byte[] Beantworte(byte[] pdu)
    {
        Anfragen.Enqueue(pdu);
        var start = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(1));
        var anzahl = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(3));
        VorAntwort?.Invoke(start);
        var adressen = Enumerable.Range(start, anzahl).Select(a => (ushort)a).ToList();
        if (pdu[0] is not (3 or 0x10) || adressen.Any(Gesperrt.Contains))
        {
            return [(byte)(pdu[0] | 0x80), 2];
        }

        if (pdu[0] == 0x10)
        {
            for (var i = 0; i < anzahl; i++)
            {
                if (!Ignoriert.Contains(adressen[i]))
                {
                    Register[adressen[i]] = BinaryPrimitives.ReadUInt16BigEndian(pdu.AsSpan(6 + (2 * i)));
                }
            }

            return pdu[..5];
        }

        var antwort = new List<byte> { 3, (byte)(anzahl * 2) };
        foreach (var a in adressen)
        {
            var wert = Register.GetValueOrDefault(a);
            antwort.Add((byte)(wert >> 8));
            antwort.Add((byte)wert);
        }

        NachAntwort?.Invoke();
        NachAntwort = null;
        return [.. antwort];
    }
}
