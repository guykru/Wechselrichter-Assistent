using UglyToad.PdfPig;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.Protokoll.Tests;

[Collection("Pdf")]
public sealed class KontrollberichtTests
{
    private static readonly DeyeModul Modul = new();

    private static readonly DateTimeOffset Zeit = new(2026, 10, 12, 9, 14, 0, TimeSpan.FromHours(2));

    private static KontrollDaten Daten(string name = "Haus Muster")
    {
        var eck = new Eckdaten("lv-15", "lv-5", 4, 9800, 0.92m, false, false);
        var anlage = new Anlage(Guid.NewGuid(), name, "Musterdorf", Anlagenart.Neu, eck,
            "SUN-15K", "SN-0000-TEST", "1.2.3", Zeit.AddYears(-1));
        return new KontrollDaten(anlage, Modul.Modelle.First(m => m.Id == "lv-15"),
            Modul.Batterien.First(b => b.Id == "lv-5"), Zeit, "Verglichen mit dem Stand vom 14.10.2025.",
            "In Ordnung mit Bemerkungen", "Solar Sell ist so gewollt.",
            [
                new Kontrollaenderung("Battery Setting, Low Batt", "20 %", "35 %", Aenderungsentscheid.Zurueckgestellt),
                new Kontrollaenderung("System Work Mode, Solar Sell", "aus", "ein", Aenderungsentscheid.Gewollt),
                new Kontrollaenderung("Firmware", "1.2.3", "1.2.4", Aenderungsentscheid.Kenntnis),
            ],
            [
                new Kontrollzeile("Battery Setting, Batt Capacity", "400 Ah", "400 Ah", Zeilenergebnis.Gleich),
                new Kontrollzeile("Battery Setting, Low Batt", "20 %", "35 %", Zeilenergebnis.Geaendert),
                new Kontrollzeile("Grid Setting, Grid Mode", "", "", Zeilenergebnis.AmDisplay),
                new Kontrollzeile("Advanced Function, Modbus SN", "", "1", Zeilenergebnis.OhneFrueheren),
            ],
            "Keine Warnungen und keine Fehler", [],
            [new Berichtsgruppe("Batterie", [new("Ladestand", "78 %"), new("Temperatur", "21.0 °C")])],
            [new Zaehlerzeile("Solarertrag", "1,204.6 kWh", "15,731.2 kWh", "14,526.6 kWh")],
            [new Kontrollpunkt("Grid Setting: Grid Mode", true), new Kontrollpunkt("Notstrom", false)],
            new DateOnly(2027, 10, 12));
    }

    private static byte[] Pdf(KontrollDaten daten)
    {
        var ziel = new MemoryStream();
        new KontrollberichtErsteller().Schreibe(daten, ziel);
        return ziel.ToArray();
    }

    private static string Text(KontrollDaten daten)
    {
        using var pdf = PdfDocument.Open(Pdf(daten));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
    }

    [Fact]
    public void Der_Bericht_nennt_Anlage_Ergebnis_und_Bemerkung()
    {
        var text = Text(Daten());

        Assert.Contains("Kontrollbericht", text);
        Assert.Contains("Haus Muster", text);
        Assert.Contains("12.10.2026, 09:14", text);
        Assert.Contains("SN-0000-TEST", text);
        Assert.Contains("In Ordnung mit Bemerkungen", text);
        Assert.Contains("Solar Sell ist so gewollt.", text);
        Assert.Contains("Verglichen mit dem Stand vom 14.10.2025.", text);
        Assert.Contains("Nächste Kontrolle 12.10.2027", text);
    }

    [Fact]
    public void Jede_Aenderung_steht_mit_frueherem_Wert_heutigem_Wert_und_Beurteilung()
    {
        var text = Text(Daten());

        Assert.Contains("Battery Setting, Low Batt 20 % 35 % am Display zurückzustellen", text);
        Assert.Contains("System Work Mode, Solar Sell aus ein so gewollt", text);
        Assert.Contains("Firmware 1.2.3 1.2.4 zur Kenntnis", text);
    }

    [Fact]
    public void Ohne_Aenderung_sagt_der_Bericht_das()
    {
        var text = Text(Daten() with { Aenderungen = [] });

        Assert.Contains("Keine Einstellung ist anders als beim früheren Stand.", text);
    }

    [Fact]
    public void Eine_offene_Aenderung_steht_als_nicht_beurteilt_im_Bericht()
    {
        var daten = Daten();

        var text = Text(daten with
        {
            Aenderungen = [daten.Aenderungen[0] with { Entscheid = Aenderungsentscheid.Offen }],
        });

        Assert.Contains("35 % nicht beurteilt", text);
    }

    [Fact]
    public void Die_Einstellungen_sagen_wie_sie_geprueft_sind()
    {
        var text = Text(Daten());

        Assert.Contains("Battery Setting, Batt Capacity 400 Ah gleich", text);
        Assert.Contains("Battery Setting, Low Batt 35 % geändert", text);
        Assert.Contains("Grid Setting, Grid Mode am Display ansehen", text);
        Assert.Contains("Advanced Function, Modbus SN 1 kein früherer Wert", text);
    }

    [Fact]
    public void Zustand_Zaehler_und_Punkte_stehen_im_Bericht()
    {
        var text = Text(Daten());

        Assert.Contains("Keine Warnungen und keine Fehler", text);
        Assert.Contains("Ladestand 78 %", text);
        Assert.Contains("Solarertrag 1,204.6 kWh 15,731.2 kWh 14,526.6 kWh", text);
        Assert.Contains("Grid Setting: Grid Mode angesehen", text);
        Assert.Contains("Notstrom nicht angesehen", text);
    }

    [Fact]
    public void Meldungen_des_Geraets_stehen_einzeln_da()
    {
        var text = Text(Daten() with { Meldungstitel = "1 Fehler", Meldungen = ["F35 Netz fehlt"] });

        Assert.Contains("1 Fehler", text);
        Assert.Contains("F35 Netz fehlt", text);
    }

    [Fact]
    public void Der_Bericht_sagt_dass_die_App_nur_gelesen_hat()
    {
        Assert.Contains("Die App hat das Gerät nur gelesen und nichts daran geändert.", Text(Daten()));
    }

    [Fact]
    public void Ohne_fruehere_Zaehler_fehlt_die_Spalte_Seither()
    {
        var text = Text(Daten() with { Zaehler = [new Zaehlerzeile("Solarertrag", "", "15,731.2 kWh", "")] });

        Assert.Contains("Solarertrag 15,731.2 kWh", text);
        Assert.DoesNotContain("Seither", text);
    }

    [Fact]
    public void Im_Demo_Modus_traegt_jede_Seite_den_Stempel()
    {
        using var pdf = PdfDocument.Open(Pdf(Daten() with { Demo = true, Bemerkung = string.Join('\n', Enumerable.Repeat("Zeile", 150)) }));

        Assert.True(pdf.NumberOfPages > 1);
        Assert.All(pdf.GetPages(), s => Assert.Contains("DEMO", s.Text));
        Assert.DoesNotContain("DEMO", Text(Daten()));
    }

    [Fact]
    public void Firmendaten_stehen_oben()
    {
        var text = Text(Daten() with { Firma = new Firma("Beispiel Solar GmbH", "Musterweg 1", "000 000 00 00", null) });

        Assert.StartsWith("Beispiel Solar GmbH", text);
    }

    [Theory]
    [InlineData(Dateinamenform.Art, false, "Kontrollbericht_Haus-Muster_2026-10-12.pdf")]
    [InlineData(Dateinamenform.Datum, false, "2026-10-12_Haus-Muster_Kontrollbericht.pdf")]
    [InlineData(Dateinamenform.Kunde, false, "Familie-Beispiel_Haus-Muster_Kontrollbericht_2026-10-12.pdf")]
    [InlineData(Dateinamenform.Art, true, "DEMO_Kontrollbericht_Haus-Muster_2026-10-12.pdf")]
    public void Der_Dateiname_folgt_der_gewaehlten_Form(Dateinamenform form, bool demo, string erwartet)
    {
        var daten = Daten() with { Namensform = form, Demo = demo, Kunde = "Familie Beispiel" };

        Assert.Equal(erwartet, KontrollberichtErsteller.Dateiname(daten));
    }

    [Fact]
    public void Sehr_lange_und_fremde_Texte_brechen_den_Bericht_nicht()
    {
        var daten = Daten(new string('x', 300) + " 😀");

        var text = Text(daten with { Bemerkung = new string('ä', 4000) + "\n\tZeile zwei" });

        Assert.Contains("Zeile zwei", text);
    }
}
