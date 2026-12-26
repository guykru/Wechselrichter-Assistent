using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WrAssistent.Verbindung;

// Ein Netz, in dem der Laptop hängt: eigene Adresse und Länge des Präfixes.
public sealed record Netz(IPAddress Ip, int Praefix);

// Ein Netzwerkadapter des Laptops mit seinen Netzen.
public sealed record Netzadapter(NetworkInterfaceType Typ, bool MitGateway, IReadOnlyList<Netz> Netze);

public static class Netze
{
    public static IReadOnlyList<Netz> Eigene() =>
        Waehle(NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .Select(n => (n.NetworkInterfaceType, Angaben: n.GetIPProperties()))
            .Select(n => new Netzadapter(n.NetworkInterfaceType,
                n.Angaben.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork
                    && !g.Address.Equals(IPAddress.Any)),
                [.. n.Angaben.UnicastAddresses.Select(a => new Netz(a.Address, a.PrefixLength))])));

    // Ohne VPN und Einwahl. Adapter mit Gateway kommen zuerst, die anderen bleiben dabei, weil der Laptop
    // auch direkt am Logger hängen kann.
    public static IReadOnlyList<Netz> Waehle(IEnumerable<Netzadapter> adapter) =>
        [.. adapter
            .Where(a => a.Typ is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Ppp
                or NetworkInterfaceType.Tunnel))
            .OrderByDescending(a => a.MitGateway)
            .SelectMany(a => a.Netze)
            .Where(n => IstPrivat(n.Ip) && n.Praefix is > 0 and < 31)
            .Distinct()];

    // Alle anderen Geräte im Netz. Bei grossen Netzen nur das /24 rund um den Laptop.
    public static IReadOnlyList<IPAddress> Adressen(Netz netz)
    {
        var eigene = Zahl(netz.Ip);
        var maske = Maske(Math.Max(netz.Praefix, 24));
        var adressen = new List<IPAddress>();
        for (var a = (eigene & maske) + 1; a < (eigene | ~maske); a++)
        {
            if (a != eigene)
            {
                adressen.Add(Adresse(a));
            }
        }

        return adressen;
    }

    public static IPAddress Rundruf(Netz netz) => Adresse(Zahl(netz.Ip) | ~Maske(netz.Praefix));

    // Gesucht wird nie im Internet.
    public static bool IstPrivat(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = ip.GetAddressBytes();
        return b[0] is 10 or 127
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254);
    }

    private static uint Maske(int praefix) => uint.MaxValue << (32 - praefix);

    private static uint Zahl(IPAddress ip) => BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());

    private static IPAddress Adresse(uint zahl)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, zahl);
        return new IPAddress(bytes);
    }
}
