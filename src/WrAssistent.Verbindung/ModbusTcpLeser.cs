using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace WrAssistent.Verbindung;

public sealed class ModbusTcpLeser : TcpLeser
{
    public const int StandardPort = 502;

    private const int KopfLaenge = 7;

    private readonly byte _adresse;
    private ushort _vorgang;

    private ModbusTcpLeser(IPAddress ip, int port, byte adresse, TimeSpan frist)
        : base(ip, port, frist) => _adresse = adresse;

    public static async Task<ModbusTcpLeser> VerbindeAsync(IPAddress ip, int port, byte adresse,
        TimeSpan frist, CancellationToken ct)
    {
        var leser = new ModbusTcpLeser(ip, port, adresse, frist);
        await leser.PruefeVerbindungAsync(ct);
        return leser;
    }

    private protected override async Task<byte[]> FrageAsync(NetworkStream strom, byte[] pdu, int antwortLaenge,
        Action? vorSenden, CancellationToken ct)
    {
        _vorgang = unchecked((ushort)(_vorgang + 1));
        var anfrage = ModbusRahmen.Tcp(_vorgang, _adresse, pdu);
        vorSenden?.Invoke();
        await strom.WriteAsync(anfrage, ct);

        while (true)
        {
            var kopf = new byte[KopfLaenge];
            await strom.ReadExactlyAsync(kopf, ct);
            var laenge = BinaryPrimitives.ReadUInt16BigEndian(kopf.AsSpan(4));
            if (BinaryPrimitives.ReadUInt16BigEndian(kopf.AsSpan(2)) != 0 || laenge is < 3 or > 254)
            {
                throw new VerbindungsFehler("Das Gerät antwortet nicht im Modbus-TCP-Format.");
            }

            var antwort = new byte[laenge - 1];
            await strom.ReadExactlyAsync(antwort, ct);
            if (BinaryPrimitives.ReadUInt16BigEndian(kopf) != _vorgang)
            {
                continue; // Antwort auf eine frühere Anfrage.
            }

            if (kopf[6] != _adresse)
            {
                throw new VerbindungsFehler($"Geantwortet hat Modbus-Adresse {kopf[6]} statt {_adresse}.");
            }

            return antwort;
        }
    }
}
