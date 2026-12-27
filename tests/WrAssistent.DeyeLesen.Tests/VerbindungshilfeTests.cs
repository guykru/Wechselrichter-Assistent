using System.Net;
using WrAssistent.Kern;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen.Tests;

public class VerbindungshilfeTests
{
    private static readonly Verbindungsangaben Keine = new();
    private static readonly VerbindungsFehler Stumm = new("Das Gerät antwortet nicht rechtzeitig.");

    private static Fund Fund(bool port8899, bool port502, uint? serie = 7) =>
        new(IPAddress.Loopback, serie, port8899, port502);

    private static Angabe?[] Felder(Hilfe hilfe) => [.. hilfe.Tipps.Select(t => t.Feld).Where(f => f is not null)];

    [Fact]
    public void Nichts_gefunden()
    {
        var hilfe = Verbindungshilfe.Rate(null, Keine);

        Assert.Equal("Es wurde kein Logger gefunden.", hilfe.Meldung);
        Assert.Contains(hilfe.Tipps, t => t.Text.Contains("Gäste-WLAN"));
        Assert.Contains(hilfe.Tipps, t => t.Text.Contains(OperatingSystem.IsMacOS() ? "Lokales Netzwerk" : "Firewall"));
        Assert.Contains(Angabe.IpAdresse, Felder(hilfe));
    }

    [Fact]
    public void Gesperrt_fragt_nach_der_Firmware()
    {
        var hilfe = Verbindungshilfe.Rate(Fund(false, false), Keine);

        Assert.Equal("Der Logger lässt keinen lokalen Zugriff zu.", hilfe.Meldung);
        Assert.Contains(Angabe.LoggerFirmware, Felder(hilfe));
        Assert.Contains(hilfe.Tipps, t => t.Text.Contains("Link2"));
    }

    [Theory]
    [InlineData("DYDA_WiBLE_1.6", true)]
    [InlineData("dyda_wible_v1.6.2", true)]
    [InlineData("1.6", true)]
    [InlineData("DYDA_WiBLE_1.7", false)]
    [InlineData("DYDA_WiBLE_1.60", false)]
    [InlineData("LSW5_11.6", false)]
    public void Bekannt_gesperrte_Firmware(string firmware, bool aktualisieren)
    {
        var hilfe = Verbindungshilfe.Rate(Fund(false, false), new(LoggerFirmware: firmware));

        Assert.Equal(aktualisieren, hilfe.Tipps[0].Text.Contains("Deye-Support"));
        Assert.DoesNotContain(hilfe.Tipps.Skip(1), t => t.Text.Contains("Deye-Support"));
    }

    [Fact]
    public void Seriennummer_fehlt() =>
        Assert.Equal([Angabe.LoggerSeriennummer, Angabe.Verbindungsart],
            Felder(Verbindungshilfe.Rate(Fund(true, false, null), Keine, new SeriennummerFehlt())));

    // Nur Angaben nennen, die für den benutzten Weg zählen.
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public void Keine_Antwort(bool port8899, bool port502, bool serieZaehlt)
    {
        var hilfe = Verbindungshilfe.Rate(Fund(port8899, port502), Keine, Stumm);

        Assert.Equal(Stumm.Message, hilfe.Meldung);
        Assert.Equal(serieZaehlt, Felder(hilfe).Contains(Angabe.LoggerSeriennummer));
        Assert.Contains(Angabe.ModbusAdresse, Felder(hilfe));
        Assert.Contains(Angabe.Verbindungsart, Felder(hilfe));
    }

    // Die Suche sah keinen Port, versucht wurde trotzdem der gewählte Weg.
    [Fact]
    public void Gewaehlte_Verbindungsart_gilt_nicht_als_gesperrt() =>
        Assert.Equal(Stumm.Message,
            Verbindungshilfe.Rate(Fund(false, false), new(Art: Verbindungsart.ModbusTcp), Stumm).Meldung);

    [Fact]
    public void Unbekanntes_Geraet_laesst_das_Modell_waehlen()
    {
        var hilfe = Verbindungshilfe.Rate(Fund(false, true), Keine, geraet: new(null, null, null, "", ""));

        Assert.Equal("Das Modell wurde nicht erkannt.", hilfe.Meldung);
        Assert.Contains(Angabe.Modell, Felder(hilfe));
        Assert.Contains("nur, wenn", hilfe.Tipps.Single(t => t.Feld == Angabe.Modell).Text);
    }

    // Für ein erkanntes, aber nicht unterstütztes Gerät gibt es keine Regeln, da hilft auch keine Eingabe.
    [Fact]
    public void Nicht_unterstuetztes_Geraet()
    {
        var hilfe = Verbindungshilfe.Rate(Fund(false, true), Keine,
            geraet: new(Batterieart.Niedervolt, 10, null, "", ""));

        Assert.Equal("Das Gerät meldet Niedervolt, 10 kW. Diese Leistung steht für Niedervolt nicht in der Liste "
            + "der unterstützten Modelle.", hilfe.Meldung);
        Assert.DoesNotContain(Angabe.Modell, Felder(hilfe));
    }

    // Auch knapp daneben bleibt daneben. Die Meldung nennt die Leistung, wie das Gerät sie meldet, nicht gerundet.
    [Theory]
    [InlineData("29.9")]
    [InlineData("29.95")]
    public void Knapp_andere_Leistung_wird_genau_genannt(string kw)
    {
        var hilfe = Verbindungshilfe.Rate(Fund(false, true), new(ModellId: "hv-30"),
            geraet: new(Batterieart.Hochvolt, decimal.Parse(kw, System.Globalization.CultureInfo.InvariantCulture),
                null, "", ""));

        Assert.StartsWith($"Das Gerät meldet Hochvolt, {kw} kW. Diese Leistung steht", hilfe.Meldung);
        Assert.DoesNotContain(Angabe.Modell, Felder(hilfe));
    }

    [Fact]
    public void Gewaehltes_Modell_passt_nicht() =>
        Assert.Equal("Das gewählte Modell passt nicht zu dem, was das Gerät meldet.",
            Verbindungshilfe.Rate(Fund(false, true), new(ModellId: "lv-15"),
                geraet: new(Batterieart.Hochvolt, null, null, "", "")).Meldung);

    // Dort ist kein Gerät. Das ist etwas anderes als ein Logger, der den Zugriff sperrt.
    [Fact]
    public void Unter_der_eingegebenen_Adresse_antwortet_nichts()
    {
        var hilfe = Verbindungshilfe.Rate(null, new(IPAddress.Loopback));

        Assert.Equal("Unter dieser Adresse antwortet kein Logger.", hilfe.Meldung);
        Assert.Contains(Angabe.IpAdresse, Felder(hilfe));
    }
}
