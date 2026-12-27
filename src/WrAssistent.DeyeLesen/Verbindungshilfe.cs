using System.Globalization;
using System.Text.RegularExpressions;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen;

// Feld nennt die Angabe, die man dafür von Hand eingeben kann.
public sealed record Tipp(string Text, Angabe? Feld = null);

public sealed record Hilfe(string Meldung, IReadOnlyList<Tipp> Tipps);

// Sagt, woran es liegen könnte und was als Nächstes zu tun ist, das Wahrscheinlichste zuerst.
// Quelle zur Logger-Firmware: Home-Assistant-Forum, siehe docs/plan-etappe-2.md. Status offen.
public static partial class Verbindungshilfe
{
    private static readonly Tipp Firewall =
        new("Fragt die Windows-Firewall nach dem Zugriff, private Netzwerke erlauben.");

    // Ohne diese Erlaubnis findet die App nichts, und macOS meldet keinen Fehler.
    private static readonly Tipp LokalesNetzwerk =
        new("Am Mac in den Systemeinstellungen unter «Datenschutz & Sicherheit», «Lokales Netzwerk» den "
            + "Wechselrichter-Assistenten einschalten.");

    private static readonly Tipp ModbusEinschalten =
        new("Auf der Webseite des Loggers unter «Link2» prüfen, ob Modbus TCP mit Port 502 eingeschaltet ist.");

    private static readonly Tipp AndereArt =
        new("Die andere Verbindungsart wählen und nochmals verbinden.", Angabe.Verbindungsart);

    private static readonly Tipp ModbusAdresse =
        new("Die Modbus-Adresse prüfen. Üblich ist 1, bei mehreren Wechselrichtern hat jeder eine eigene.",
            Angabe.ModbusAdresse);

    private static readonly Tipp Seriennummer =
        new("Die Seriennummer des Loggers prüfen. Sie steht auf dem Logger, nicht auf dem Wechselrichter.",
            Angabe.LoggerSeriennummer);

    public static Hilfe Rate(Fund? fund, Verbindungsangaben angaben, VerbindungsFehler? fehler = null,
        Geraet? geraet = null)
    {
        var ziel = angaben.Ergaenze(fund);
        return (ziel, fehler, geraet) switch
        {
            (null, _, _) => new("Es wurde kein Logger gefunden.",
            [
                new("Laptop und Logger müssen im gleichen Netz sein. Ein Gäste-WLAN oder VPN trennt sie."),
                OperatingSystem.IsMacOS() ? LokalesNetzwerk : Firewall,
                new("Die IP-Adresse des Loggers im Router nachschauen und von Hand eingeben.", Angabe.IpAdresse),
            ]),
            _ when fund is null && angaben.Art == Verbindungsart.Automatisch => new(
                "Unter dieser Adresse antwortet kein Logger.",
            [
                new("Die IP-Adresse prüfen. Der Router vergibt manchmal eine neue.", Angabe.IpAdresse),
                new("Prüfen, ob der Logger Strom und Netz hat. Laptop und Logger müssen im gleichen Netz sein."),
                new("Die Verbindungsart fest wählen. Dann versucht es die App auch ohne Antwort.", Angabe.Verbindungsart),
            ]),
            (_, null, { ModellId: null, AndereArt: { } andere }) => new(
                $"Das Gerät meldet sich als {andere}. Diese Geräteart kennt die App nicht.",
            [
                new("Prüfen, ob die Adresse zum richtigen Gerät gehört.", Angabe.IpAdresse),
                new("Ein Modell von Hand zu wählen hilft hier nicht. Die Sollwerte würden nicht zum Gerät passen."),
            ]),
            (_, null, { ModellId: null, Art: { } art, LeistungKw: { } kw }) => new(
                $"Das Gerät meldet {art}, {kw.ToString("0.####", CultureInfo.InvariantCulture)} kW. "
                    + $"Diese Leistung steht für {art} nicht in der Liste der unterstützten Modelle.",
                [new("Die App berechnet dafür keine Sollwerte. Der Testbericht hilft, das Gerät später aufzunehmen.")]),
            (_, null, { ModellId: null }) => new(angaben.ModellId is null
                ? "Das Modell wurde nicht erkannt."
                : "Das gewählte Modell passt nicht zu dem, was das Gerät meldet.",
            [
                new("Prüfen, ob die Adresse wirklich zum Wechselrichter gehört und nicht etwa zu einer Wärmepumpe.",
                    Angabe.IpAdresse),
                new("Das Modell vom Typenschild ablesen und von Hand wählen. Das gilt nur, wenn das Gerät selbst nichts "
                    + "anderes meldet.", Angabe.Modell),
                AndereArt,
            ]),
            ({ Port8899: false, Port502: false }, _, _) => new("Der Logger lässt keinen lokalen Zugriff zu.",
                Gesperrt(angaben.LoggerFirmware)),
            (_, SeriennummerFehlt, _) => new(fehler.Message,
            [
                new("Die Seriennummer des Loggers eingeben. Sie steht auf dem Logger, nicht auf dem Wechselrichter.",
                    Angabe.LoggerSeriennummer),
                AndereArt,
            ]),
            _ => new(fehler?.Message ?? "Die Verbindung ist gescheitert.",
            [
                .. IstGesperrteFirmware(angaben.LoggerFirmware) ? [Aktualisieren(angaben.LoggerFirmware!)] : (Tipp[])[],
                .. ziel.Port8899 ? [Seriennummer] : (Tipp[])[],
                ModbusAdresse,
                AndereArt,
                .. ziel.Port502 ? [ModbusEinschalten] : (Tipp[])[],
            ]),
        };
    }

    private static Tipp[] Gesperrt(string? firmware) => firmware switch
    {
        null =>
        [
            new("Die Firmware-Version des Loggers nachschauen und hier eingeben.", Angabe.LoggerFirmware),
            ModbusEinschalten,
            AndereArt,
        ],
        _ when IstGesperrteFirmware(firmware) => [Aktualisieren(firmware), ModbusEinschalten],
        _ => [ModbusEinschalten, AndereArt],
    };

    private static Tipp Aktualisieren(string firmware) =>
        new($"Mit der Logger-Firmware {firmware} ging der lokale Zugriff in einem bekannten Fall nicht. "
            + "Den Deye-Support (service@deye.com.cn) um eine neuere Version bitten.", Angabe.LoggerFirmware);

    private static bool IstGesperrteFirmware(string? firmware) =>
        firmware is not null && GesperrteFirmware().IsMatch(firmware);

    [GeneratedRegex(@"^(DYDA_WiBLE\D*)?1\.6(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GesperrteFirmware();
}
