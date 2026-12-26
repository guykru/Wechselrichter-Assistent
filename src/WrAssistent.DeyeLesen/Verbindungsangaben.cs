using System.Globalization;
using System.Net;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen;

public enum Verbindungsart { Automatisch, Solarman, ModbusTcp }

public enum Angabe { IpAdresse, LoggerSeriennummer, ModbusAdresse, Verbindungsart, LoggerFirmware, Modell }

// Was der Installateur von Hand eingibt, wenn die App es nicht selbst herausfindet. Alles darf fehlen.
public sealed record Verbindungsangaben(IPAddress? Ip = null, uint? LoggerSerie = null, byte ModbusAdresse = 1,
    Verbindungsart Art = Verbindungsart.Automatisch, string? LoggerFirmware = null, string? ModellId = null)
{
    // Leere Felder sind erlaubt. null, sobald ein Feld nicht stimmt; dann steht der Grund in fehler.
    public static Verbindungsangaben? Lies(string? ip, string? serie, string? modbusAdresse, Verbindungsart art,
        string? firmware, string? modellId, out IReadOnlyDictionary<Angabe, string> fehler)
    {
        var gefunden = new Dictionary<Angabe, string>();
        fehler = gefunden;
        var angaben = new Verbindungsangaben(Art: art, LoggerFirmware: Text(firmware), ModellId: Text(modellId));

        if (Text(ip) is { } ipText)
        {
            // Vier Teile verlangen, sonst liest .NET «192.168.1» als 192.168.0.1.
            if (ipText.Count(z => z == '.') == 3 && IPAddress.TryParse(ipText, out var adresse)
                && Netze.IstPrivat(adresse))
            {
                angaben = angaben with { Ip = adresse };
            }
            else
            {
                gefunden[Angabe.IpAdresse] = "Bitte eine Adresse aus dem eigenen Netz eingeben, z. B. 192.168.1.20.";
            }
        }

        if (Text(serie) is { } serieText)
        {
            if (uint.TryParse(serieText, NumberStyles.None, CultureInfo.InvariantCulture, out var nummer) && nummer > 0)
            {
                angaben = angaben with { LoggerSerie = nummer };
            }
            else
            {
                gefunden[Angabe.LoggerSeriennummer] =
                    "Bitte nur die Ziffern der Seriennummer eingeben. Sie steht auf dem Logger, nicht auf dem Wechselrichter.";
            }
        }

        if (Text(modbusAdresse) is { } adresseText)
        {
            if (byte.TryParse(adresseText, NumberStyles.None, CultureInfo.InvariantCulture, out var zahl)
                && zahl is >= 1 and <= 247)
            {
                angaben = angaben with { ModbusAdresse = zahl };
            }
            else
            {
                gefunden[Angabe.ModbusAdresse] = "Bitte eine Zahl von 1 bis 247 eingeben.";
            }
        }

        return gefunden.Count == 0 ? angaben : null;
    }

    // Von Hand geht vor gefunden. null heisst: weder gefunden noch eine Adresse eingegeben.
    public Fund? Ergaenze(Fund? fund)
    {
        // Ports und Seriennummer eines gefundenen Loggers gelten nicht für eine andere Adresse.
        var basis = Ip is not null && !Ip.Equals(fund?.Ip) ? new Fund(Ip, null, false, false) : fund;
        if (basis is null)
        {
            return null;
        }

        return new Fund(basis.Ip, LoggerSerie ?? basis.LoggerSerie,
            Art == Verbindungsart.Solarman || (Art == Verbindungsart.Automatisch && basis.Port8899),
            Art == Verbindungsart.ModbusTcp || (Art == Verbindungsart.Automatisch && basis.Port502));
    }

    private static string? Text(string? eingabe) => string.IsNullOrWhiteSpace(eingabe) ? null : eingabe.Trim();
}
