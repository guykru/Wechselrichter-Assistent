using System.Net;
using System.Net.Sockets;

namespace WrAssistent.Verbindung;

public sealed class SolarmanLeser : TcpLeser
{
    public const int StandardPort = 8899;

    private readonly uint _loggerSerie;
    private readonly byte _adresse;
    private byte _laufnummer = (byte)Random.Shared.Next(1, 255);

    private SolarmanLeser(IPAddress ip, int port, uint loggerSerie, byte adresse, TimeSpan frist)
        : base(ip, port, frist)
    {
        _loggerSerie = loggerSerie;
        _adresse = adresse;
    }

    public static async Task<SolarmanLeser> VerbindeAsync(IPAddress ip, int port, uint loggerSerie,
        byte adresse, TimeSpan frist, CancellationToken ct)
    {
        var leser = new SolarmanLeser(ip, port, loggerSerie, adresse, frist);
        await leser.PruefeVerbindungAsync(ct);
        return leser;
    }

    private protected override async Task<ushort[]> FrageAsync(NetworkStream strom, ushort start,
        ushort anzahl, CancellationToken ct)
    {
        _laufnummer = unchecked((byte)(_laufnummer + 1));
        var rtu = ModbusRahmen.RtuAnfrage(_adresse, start, anzahl);
        await strom.WriteAsync(SolarmanRahmen.Anfrage(_laufnummer, _loggerSerie, rtu), ct);

        while (true)
        {
            var kopf = new byte[SolarmanRahmen.KopfLaenge];
            await strom.ReadExactlyAsync(kopf, ct);
            var rest = new byte[SolarmanRahmen.RestLaenge(kopf)];
            await strom.ReadExactlyAsync(rest, ct);

            var antwort = SolarmanRahmen.LiesAntwort([.. kopf, .. rest], _laufnummer, _loggerSerie);
            if (antwort is not null)
            {
                return ModbusRahmen.LiesRtuAntwort(antwort, _adresse, anzahl);
            }
        }
    }
}
