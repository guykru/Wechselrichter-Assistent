using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WrAssistent.Verbindung;

// Ein Netz, in dem der Laptop hängt: eigene Adresse und Länge des Präfixes.
public sealed record Netz(IPAddress Ip, int Praefix);

public static class Netze
{
    public static IReadOnlyList<Netz> Eigene() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => IstPrivat(a.Address) && a.PrefixLength is > 0 and < 31)
            .Select(a => new Netz(a.Address, a.PrefixLength))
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
