using System.Net;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using Verbindungsart = WrAssistent.DeyeLesen.Verbindungsart;

namespace WrAssistent.App;

/// <summary>Merkt sich pro Anlage in der Datenbank, womit ihr Gerät zuletzt erreicht werden sollte.</summary>
public static class Verbindungsablage
{
    /// <summary>null, wenn für diese Anlage noch nichts eingegeben oder gefunden wurde.</summary>
    public static Verbindungsangaben? Verbindungsangaben(this AnlagenSpeicher speicher, Guid anlageId) =>
        speicher.Verbindung(anlageId) is { } v
            ? new Verbindungsangaben(
                IPAddress.TryParse(v.IpAdresse, out var ip) ? ip : null,
                v.LoggerSeriennummer is > 0 and <= uint.MaxValue ? (uint)v.LoggerSeriennummer : null,
                v.ModbusAdresse is > 0 and <= byte.MaxValue ? (byte)v.ModbusAdresse : (byte)1,
                v.Verbindungsart is { } art ? Enum.Parse<Verbindungsart>(art.ToString()) : Verbindungsart.Automatisch,
                v.LoggerFirmware, v.ModellId)
            : null;

    public static void MerkeVerbindung(this AnlagenSpeicher speicher, Guid anlageId, Verbindungsangaben angaben) =>
        speicher.SpeichereVerbindung(new Verbindungsdaten(anlageId, angaben.Ip?.ToString(), angaben.LoggerSerie,
            angaben.ModbusAdresse, Enum.Parse<Daten.Verbindungsart>(angaben.Art.ToString()), angaben.LoggerFirmware,
            angaben.ModellId));
}
