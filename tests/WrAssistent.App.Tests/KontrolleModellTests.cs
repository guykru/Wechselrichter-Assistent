using System.Net;
using UglyToad.PdfPig;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Attrappe;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.Tests;

public sealed class KontrolleModellTests : IAsyncDisposable
{
    private static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    private readonly Testuhr _uhr = new();
    private readonly Testumgebung _t;
    private readonly DeyeAttrappe _geraet = new(false, Beispiel.MitInfo());
    private readonly Testdialoge _dialoge;
    private bool _geraetAus;

    public KontrolleModellTests()
    {
        _t = new Testumgebung(uhr: _uhr);
        _dialoge = new Testdialoge { Pdf = Path.Combine(_t.Ordner, "kontrolle.pdf") };
        _t.Haupt.Dialoge = _dialoge;
        // Die Uhr des Geräts geht richtig, solange ein Test sie nicht verstellt.
        StelleGeraeteuhr(TimeSpan.Zero);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_geraetAus)
        {
            await _geraet.DisposeAsync();
        }

        _t.Dispose();
    }

    private void StelleGeraeteuhr(TimeSpan abweichung)
    {
        var z = _t.Haupt.Dienste.Jetzt.DateTime + abweichung;
        (_geraet.Register[62], _geraet.Register[63], _geraet.Register[64]) = (
            (ushort)(((z.Year - 2000) << 8) | z.Month), (ushort)((z.Day << 8) | z.Hour),
            (ushort)((z.Minute << 8) | z.Second));
    }

    private Anlage Lege(bool mitKunde = true, Eckdaten? eckdaten = null, string seriennummer = "")
    {
        var anlage = _t.Lege(eckdaten ?? Fuenfzehn, kunde: mitKunde ? _t.LegeKunde() : null);
        if (seriennummer.Length > 0)
        {
            _t.Speicher.Speichere(anlage = anlage with { Seriennummer = seriennummer });
        }

        _t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        return anlage;
    }

    private KontrolleModell Oeffne(Anlage anlage) =>
        new(_t.Haupt, _t.Oeffne(anlage), AuslesenModellTests.Zugang(modbus: _geraet));

    private void Ist(Anlage anlage, string id, string wert) => _t.Speicher.SpeichereIstwert(
        new Istwert(anlage.Id, id, wert, _t.Haupt.Dienste.Jetzt.AddYears(-1), Herkunft.Ausgelesen));

    private static string Flach(string text) => text.Replace('\u00a0', ' ').Replace('\u202f', ' ');

    private static Aenderungskarte Aenderung(KontrolleModell m, string name) =>
        Assert.Single(m.Aenderungen, a => a.Name == name);

    [Fact]
    public void Ohne_bekanntes_Geraet_fuehrt_die_Seite_zum_Auslesen()
    {
        var anlage = _t.Lege(Fuenfzehn);

        using var m = new KontrolleModell(_t.Haupt, _t.Oeffne(anlage), AuslesenModellTests.Zugang(modbus: _geraet));

        Assert.True(m.BrauchtVerbindung);
        Assert.False(m.LiesCommand.CanExecute(null));
        Assert.True(m.ZeigtStart);
    }

    [Fact]
    public async Task Die_erste_Kontrolle_hat_keinen_frueheren_Stand_und_zeigt_keine_Aenderung()
    {
        using var m = Oeffne(Lege());
        Assert.Equal("Noch keine Kontrolle.", m.LetzteKontrolle);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtErgebnis);
        Assert.Null(m.Hilfe);
        Assert.Null(m.Sperre);
        Assert.Empty(m.Aenderungen);
        Assert.Equal("Keine Einstellung ist anders", m.Titel);
        Assert.Contains("Es gibt noch keinen früheren Stand", m.Vergleichstext);
        Assert.Contains(m.Zeilen, z => z is { Name: "Batt Capacity", Ergebnis: Zeilenergebnis.OhneFrueheren }
            && Flach(z.Heute) == "400 Ah");
        Assert.All(m.Zaehler, z => Assert.Equal(("", ""), (z.Frueher, z.Seither)));
        Assert.False(m.HatSeither);
    }

    // Was nur bei der Anlage eingetippt ist, stand nie am Gerät. Es ist kein früherer Stand.
    [Fact]
    public async Task Ein_nur_vorgesehener_Wert_ist_kein_frueherer_Stand()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.kapazitaet", "400");
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "180";
        zeile.Uebernimm();
        using var m = Oeffne(anlage);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Empty(m.Aenderungen);
        Assert.Contains(m.Zeilen, z => z is { Name: "Max A Charge", Ergebnis: Zeilenergebnis.OhneFrueheren, Frueher: "" });
        Assert.Contains(m.Zeilen, z => z is { Name: "Batt Capacity", Ergebnis: Zeilenergebnis.Gleich });
    }

    [Fact]
    public async Task Die_Kontrolle_liest_nur()
    {
        using var m = Oeffne(Lege());

        await m.LiesCommand.ExecuteAsync(null);

        Assert.NotEmpty(_geraet.Anfragen);
        Assert.All(_geraet.Anfragen, a => Assert.Equal(3, a[0]));
    }

    [Fact]
    public async Task Was_anders_ist_als_die_gespeicherten_Werte_steht_unter_den_Aenderungen()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.schwach", "10");
        Ist(anlage, "batterie.kapazitaet", "400");
        Ist(anlage, "solarverkauf", "aus");
        _geraet.Register[117] = 35;
        _geraet.Register[145] = 1;
        using var m = Oeffne(anlage);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Equal(["Low Batt", "Solar Sell"], m.Aenderungen.Select(a => a.Name));
        var schwach = Aenderung(m, "Low Batt");
        Assert.Equal(("10 %", "35 %", true), (Flach(schwach.Frueher), Flach(schwach.Heute), schwach.IstOffen));
        Assert.Equal("2 Einstellungen sind anders", m.Titel);
        Assert.Contains("den gespeicherten Werten der Anlage", m.Vergleichstext);
        Assert.Contains(m.Zeilen, z => z is { Name: "Batt Capacity", Ergebnis: Zeilenergebnis.Gleich });
        Assert.Contains(m.Zeilen, z => z is { Name: "Low Batt", Ergebnis: Zeilenergebnis.Geaendert });
    }

    [Fact]
    public async Task Gleiche_Werte_in_anderer_Schreibweise_sind_keine_Aenderung()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.kapazitaet", "400.0");
        using var m = Oeffne(anlage);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Empty(m.Aenderungen);
    }

    [Fact]
    public async Task Jede_Aenderung_laesst_sich_beurteilen_und_das_Urteil_wieder_aendern()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.schwach", "10");
        _geraet.Register[117] = 35;
        using var m = Oeffne(anlage);
        await m.LiesCommand.ExecuteAsync(null);
        var zeile = Aenderung(m, "Low Batt");

        zeile.ZurueckCommand.Execute(null);

        Assert.Equal((false, "Stelle ich am Display zurück"), (zeile.IstOffen, zeile.Urteil));
        Assert.Contains("Die App ändert nichts am Gerät.", zeile.Hinweis);
        Assert.Contains("10 %", Flach(zeile.Hinweis!));
        Assert.Equal("Alle Änderungen beurteilt", m.Titel);

        zeile.GewolltCommand.Execute(null);
        Assert.Equal(("Ist so gewollt", null), (zeile.Urteil, zeile.Hinweis));

        zeile.AendernCommand.Execute(null);
        Assert.True(zeile.IstOffen);
        Assert.Equal("1 Einstellung ist anders", m.Titel);
    }

    [Fact]
    public async Task Was_die_App_nicht_lesen_kann_steht_zum_Abhaken_da()
    {
        using var m = Oeffne(Lege());

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Contains(m.Punkte, p => p.Text == "Grid Set1: Grid Mode, Phase Type, Grid Level");
        // Für das 15-kW-Gerät ist «LoadFirst» noch nicht bestätigt, darum auch am Display.
        Assert.Contains(m.Punkte, p => p.Text.Contains("LoadFirst"));
        Assert.DoesNotContain(m.Punkte, p => p.Text.Contains("Batt Capacity"));
        Assert.Contains(m.Zeilen, z => z is { Name: "Grid Mode", Ergebnis: Zeilenergebnis.AmDisplay, Heute: "" });
        Assert.All(m.Punkte, p => Assert.False(p.Abgehakt));
        Assert.Equal($"0 von {m.Punkte.Count} abgehakt", m.Punktestand);

        m.Punkte[0].Abgehakt = true;

        Assert.Equal($"1 von {m.Punkte.Count} abgehakt", m.Punktestand);
    }

    [Fact]
    public async Task Eigene_Punkte_sind_vorgegeben_und_lassen_sich_aendern()
    {
        var anlage = Lege();
        using (var m = Oeffne(anlage))
        {
            await m.LiesCommand.ExecuteAsync(null);
            Assert.Equal(["Gerät und Kabel: keine sichtbaren Schäden, Anschlüsse fest",
                "Lüftung: Kühlrippen und Lüfter frei und sauber",
                "Notstrom: Ausgang liefert Strom ohne Netz"], m.Punkte.Where(p => p.Eigener).Select(p => p.Text));

            m.EigenePunkteText = "Zählerkasten angesehen\n\n  Blitzschutz  \n";
            m.SpeicherePunkteCommand.Execute(null);

            Assert.Equal(["Zählerkasten angesehen", "Blitzschutz"], m.Punkte.Where(p => p.Eigener).Select(p => p.Text));
        }

        using var neu = Oeffne(anlage);
        await neu.LiesCommand.ExecuteAsync(null);
        Assert.Equal(["Zählerkasten angesehen", "Blitzschutz"], neu.Punkte.Where(p => p.Eigener).Select(p => p.Text));
    }

    [Fact]
    public async Task Das_Aendern_der_eigenen_Punkte_behaelt_gesetzte_Haken()
    {
        using var m = Oeffne(Lege());
        await m.LiesCommand.ExecuteAsync(null);
        m.Punkte.First(p => !p.Eigener).Abgehakt = true;
        m.Punkte.First(p => p.Eigener).Abgehakt = true;

        m.EigenePunkteText += "\nBlitzschutz";
        m.SpeicherePunkteCommand.Execute(null);

        Assert.True(m.Punkte.First(p => !p.Eigener).Abgehakt);
        Assert.True(m.Punkte.First(p => p.Eigener).Abgehakt);
        Assert.False(m.Punkte.Last().Abgehakt);
    }

    [Fact]
    public async Task Zustand_des_Geraets_steht_in_Meldungen_Batterie_und_Geraet()
    {
        _geraet.Register[557] = 4;
        StelleGeraeteuhr(TimeSpan.FromMinutes(7));
        using var m = Oeffne(Lege());

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Equal("1 Fehler", m.Meldungstitel);
        Assert.Equal("F35", Assert.Single(m.Meldungen).Code);
        Assert.Contains(m.Batterie, z => z is { Name: "Ladestand", Wert: "64 %" });
        Assert.Contains(m.Geraet, z => z is { Name: "Wechselrichter", Wert: "ein" });
        Assert.Equal(("geht 7 Min. vor", true), (m.Uhrvergleich, m.UhrFalsch));
        Assert.Equal(6, m.Zaehler.Count);
    }

    [Fact]
    public async Task Meldet_das_Geraet_eine_andere_Seriennummer_gibt_es_keinen_Vergleich()
    {
        using var m = Oeffne(Lege(seriennummer: "ANDERE0002"));

        await m.LiesCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtStart);
        Assert.Contains("TEST000001", m.Sperre);
        Assert.Contains("«Gerät auslesen»", m.Sperre);
        Assert.Empty(m.Zeilen);
    }

    [Fact]
    public async Task Steht_in_den_Eckdaten_ein_anderes_Modell_gibt_es_keinen_Vergleich()
    {
        using var m = Oeffne(Lege(eckdaten: Testumgebung.Zwoelf));

        await m.LiesCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtStart);
        Assert.Contains("Deye 15 kW Niedervolt", m.Sperre);
        Assert.Empty(m.Zeilen);
    }

    [Fact]
    public async Task Antwortet_das_Geraet_nicht_bleibt_die_Seite_am_Anfang_und_sagt_warum()
    {
        var anlage = Lege();
        await _geraet.DisposeAsync();
        _geraetAus = true;
        using var m = Oeffne(anlage);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtStart);
        Assert.NotNull(m.Hilfe);
        Assert.False(m.Liest);
        Assert.Null(m.Ungespeichert);
    }

    [Fact]
    public async Task Liefert_das_Geraet_keine_Geraeteinfo_laesst_sich_die_Kontrolle_trotzdem_machen()
    {
        for (ushort a = 500; a < 700; a++)
        {
            _geraet.Gesperrt.Add(a);
        }

        using var m = Oeffne(Lege());

        await m.LiesCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtErgebnis);
        Assert.True(m.Unvollstaendig);
        Assert.NotEmpty(m.Zeilen);
    }

    [Fact]
    public async Task Eine_begonnene_Kontrolle_warnt_vor_dem_Verlassen()
    {
        using var m = Oeffne(Lege());
        Assert.Null(m.Ungespeichert);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Equal("Die Kontrolle ist noch nicht abgeschlossen. Was du gelesen und beurteilt hast, geht verloren.",
            m.Ungespeichert);
    }

    [Fact]
    public async Task Der_Abschluss_schlaegt_ein_Ergebnis_vor()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.schwach", "10");
        using var m = Oeffne(anlage);
        await m.LiesCommand.ExecuteAsync(null);
        foreach (var punkt in m.Punkte)
        {
            punkt.Abgehakt = true;
        }

        m.ZumAbschlussCommand.Execute(null);
        Assert.True(m.ZeigtAbschluss);
        Assert.Equal("In Ordnung", m.Ergebnis.Name);

        m.ZurKontrolleCommand.Execute(null);
        m.Punkte[0].Abgehakt = false;
        m.ZumAbschlussCommand.Execute(null);
        Assert.Equal("In Ordnung mit Bemerkungen", m.Ergebnis.Name);
        Assert.Equal(["In Ordnung", "In Ordnung mit Bemerkungen", "Nacharbeit nötig"], m.Ergebnisse.Select(e => e.Name));
    }

    private async Task<string> Vorschlag()
    {
        using var m = Oeffne(Lege());
        await m.LiesCommand.ExecuteAsync(null);
        foreach (var punkt in m.Punkte)
        {
            punkt.Abgehakt = true;
        }

        m.ZumAbschlussCommand.Execute(null);
        return m.Ergebnis.Name;
    }

    [Fact]
    public async Task Nicht_gelesene_Meldungen_sind_nicht_einfach_in_Ordnung()
    {
        for (ushort a = 500; a < 700; a++)
        {
            _geraet.Gesperrt.Add(a);
        }

        Assert.Equal("In Ordnung mit Bemerkungen", await Vorschlag());
    }

    [Fact]
    public async Task Eine_falsche_Uhr_ist_nicht_einfach_in_Ordnung()
    {
        StelleGeraeteuhr(TimeSpan.FromMinutes(7));

        Assert.Equal("In Ordnung mit Bemerkungen", await Vorschlag());
    }

    [Fact]
    public async Task Ein_Fehler_am_Geraet_schlaegt_Nacharbeit_vor()
    {
        _geraet.Register[557] = 4;

        Assert.Equal("Nacharbeit nötig", await Vorschlag());
    }

    [Fact]
    public async Task Der_Bericht_nennt_die_eben_gelesene_Firmware()
    {
        var anlage = Lege();
        _t.Speicher.Speichere(anlage = anlage with { Firmware = "Protokoll 1.5, Haupt 2005-1100, Kommunikation 1001-C000" });
        using var m = await BisAbschluss(anlage);

        await m.SchliesseAbCommand.ExecuteAsync(null);

        using var pdf = PdfDocument.Open(_dialoge.Pdf!);
        var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
        Assert.Contains("Firmware MAIN 2005-1128-1807, HMI 1001-C047, gelesen am 15.06.2026", text);
        // Die Angaben der Anlage gehören dem Auslesen.
        Assert.Contains("2005-1100", _t.Speicher.Alle().Single().Firmware);
    }

    private async Task<KontrolleModell> BisAbschluss(Anlage anlage)
    {
        var m = Oeffne(anlage);
        await m.LiesCommand.ExecuteAsync(null);
        m.ZumAbschlussCommand.Execute(null);
        return m;
    }

    [Fact]
    public async Task Der_Abschluss_schreibt_das_PDF_legt_es_in_den_Verlauf_und_merkt_den_Stand()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.schwach", "10");
        _geraet.Register[117] = 35;
        using var m = await BisAbschluss(anlage);
        Aenderung(m, "Low Batt").GewolltCommand.Execute(null);
        m.Bemerkung = "Kunde will mehr Reserve.";

        await m.SchliesseAbCommand.ExecuteAsync(null);

        Assert.Null(m.Fehler);
        Assert.True(m.ZeigtStart);
        Assert.Null(m.Ungespeichert);
        Assert.Contains("kontrolle.pdf", m.Abgeschlossen);
        Assert.Equal("2005-1128-1807", Assert.Single(_t.Haupt.Dienste.Firmware.Staende()).Value.Main);
        Assert.Equal("Kontrollbericht_Haus-Beispiel_2026-06-15.pdf", _dialoge.Vorschlag);
        using (var pdf = PdfDocument.Open(_dialoge.Pdf!))
        {
            var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
            Assert.Contains("Familie Beispiel", text);
            Assert.Contains("Low Batt 10 % 35 % so gewollt", Flach(text));
            Assert.Contains("Kunde will mehr Reserve.", text);
            Assert.Contains("Nächste Kontrolle 15.06.2027", text);
        }

        var eintrag = Assert.Single(_t.Haupt.Dienste.Verlauf.Alle());
        Assert.Equal((Verlaufsart.Kontrollbericht, anlage.Id, "In Ordnung mit Bemerkungen. 1 Einstellung geändert."),
            (eintrag.Art, eintrag.AnlageId!.Value, eintrag.Text));
        Assert.Equal(File.ReadAllBytes(_dialoge.Pdf!), _t.Haupt.Dienste.Verlauf.Pdf(eintrag.Id));
        Assert.NotNull(_t.Haupt.Dienste.Kontrollen.Letzte(anlage.Id));
        Assert.Equal("Letzte Kontrolle am 15.06.2026.", m.LetzteKontrolle);
        // Die Werte der Anlage gehören dem Auslesen. Die Kontrolle rührt sie nicht an.
        Assert.Equal("10", Assert.Single(_t.Speicher.Istwerte(anlage.Id)).Wert);
    }

    [Fact]
    public async Task Der_Abschluss_merkt_die_Erinnerung_in_einem_Jahr()
    {
        var anlage = Lege();
        using var m = await BisAbschluss(anlage);
        Assert.True(m.KannErinnern);
        Assert.True(m.Erinnern);
        Assert.Equal("In einem Jahr erinnern, am 15.06.2027", m.Erinnerungstext);

        await m.SchliesseAbCommand.ExecuteAsync(null);

        var erinnerung = Assert.Single(_t.Haupt.Dienste.Erinnerungen.Offene());
        Assert.Equal((new DateOnly(2027, 6, 15), "Haus Beispiel: Jahreskontrolle"), (erinnerung.Faellig, erinnerung.Text));
    }

    [Fact]
    public async Task Ohne_Haken_gibt_es_keine_Erinnerung_und_kein_Datum_im_Bericht()
    {
        using var m = await BisAbschluss(Lege());
        m.Erinnern = false;

        await m.SchliesseAbCommand.ExecuteAsync(null);

        Assert.Empty(_t.Haupt.Dienste.Erinnerungen.Offene());
        using var pdf = PdfDocument.Open(_dialoge.Pdf!);
        Assert.DoesNotContain("Nächste Kontrolle", string.Join(' ', pdf.GetPages().Select(s => s.Text)));
    }

    [Fact]
    public async Task Eine_Anlage_ohne_Kunde_bekommt_den_Bericht_aber_keine_Erinnerung()
    {
        var anlage = Lege(mitKunde: false);
        using var m = await BisAbschluss(anlage);
        Assert.False(m.KannErinnern);

        await m.SchliesseAbCommand.ExecuteAsync(null);

        Assert.Null(m.Fehler);
        Assert.Single(_t.Haupt.Dienste.Verlauf.Alle());
        Assert.NotNull(_t.Haupt.Dienste.Kontrollen.Letzte(anlage.Id));
    }

    [Fact]
    public async Task Wird_der_Ort_fuer_das_PDF_nicht_gewaehlt_bleibt_die_Kontrolle_offen()
    {
        var anlage = Lege();
        using var m = await BisAbschluss(anlage);
        _dialoge.Pdf = null;

        await m.SchliesseAbCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtAbschluss);
        Assert.Empty(_t.Haupt.Dienste.Verlauf.Alle());
        Assert.Null(_t.Haupt.Dienste.Kontrollen.Letzte(anlage.Id));
        Assert.Empty(_t.Haupt.Dienste.Erinnerungen.Offene());
    }

    [Fact]
    public async Task Laesst_sich_das_PDF_nicht_schreiben_bleibt_die_Kontrolle_offen_und_sagt_warum()
    {
        var anlage = Lege();
        using var m = await BisAbschluss(anlage);
        _dialoge.Pdf = Path.Combine(_t.Ordner, "gibt-es-nicht", "k.pdf");

        await m.SchliesseAbCommand.ExecuteAsync(null);

        Assert.True(m.ZeigtAbschluss);
        Assert.Contains("Das PDF ist nicht gespeichert.", m.Fehler);
        Assert.Null(_t.Haupt.Dienste.Kontrollen.Letzte(anlage.Id));
    }

    [Fact]
    public async Task Die_naechste_Kontrolle_vergleicht_mit_der_letzten()
    {
        var anlage = Lege();
        using (var erste = await BisAbschluss(anlage))
        {
            await erste.SchliesseAbCommand.ExecuteAsync(null);
        }

        _uhr.Vor(TimeSpan.FromDays(365));
        StelleGeraeteuhr(TimeSpan.Zero);
        _geraet.Register[117] = 35;
        _geraet.Register[15] = 0x1129;
        (_geraet.Register[534], _geraet.Register[535]) = (133456 & 0xFFFF, 133456 >> 16);
        using var m = Oeffne(anlage);
        Assert.Equal("Letzte Kontrolle am 15.06.2026.", m.LetzteKontrolle);

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Contains("der Kontrolle vom 15.06.2026", m.Vergleichstext);
        Assert.Equal(("10 %", "35 %"), (Flach(Aenderung(m, "Low Batt").Frueher), Flach(Aenderung(m, "Low Batt").Heute)));
        Assert.Contains(m.Zeilen, z => z is { Name: "Batt Capacity", Ergebnis: Zeilenergebnis.Gleich });
        Assert.NotNull(m.Firmware);
        Assert.Contains("1129", m.Firmware);
        var solar = Assert.Single(m.Zaehler, z => z.Name == "Solarertrag");
        Assert.Equal(("12 345.6 kWh", "13 345.6 kWh", "1 000.0 kWh"),
            (Flach(solar.Frueher), Flach(solar.Heute), Flach(solar.Seither)));
        Assert.True(m.HatSeither);
    }

    [Fact]
    public async Task Was_am_Display_zurueckgestellt_wird_gilt_beim_naechsten_Mal_mit_dem_frueheren_Wert()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.schwach", "10");
        _geraet.Register[117] = 35;
        using (var erste = await BisAbschluss(anlage))
        {
            Aenderung(erste, "Low Batt").ZurueckCommand.Execute(null);
            await erste.SchliesseAbCommand.ExecuteAsync(null);
        }

        // Nach dem Abschluss am Display zurückgestellt, ohne neu auszulesen.
        _geraet.Register[117] = 10;
        using (var zweite = Oeffne(anlage))
        {
            await zweite.LiesCommand.ExecuteAsync(null);
            Assert.Empty(zweite.Aenderungen);
        }

        // Doch nicht zurückgestellt: Dann fällt es wieder auf.
        _geraet.Register[117] = 35;
        using var dritte = Oeffne(anlage);
        await dritte.LiesCommand.ExecuteAsync(null);
        Assert.Equal("Low Batt", Assert.Single(dritte.Aenderungen).Name);
    }

    [Fact]
    public async Task Neu_auslesen_behaelt_Urteile_und_Haken_zu_dem_was_gleich_geblieben_ist()
    {
        var anlage = Lege();
        Ist(anlage, "batterie.schwach", "10");
        Ist(anlage, "solarverkauf", "aus");
        _geraet.Register[117] = 35;
        _geraet.Register[145] = 1;
        using var m = Oeffne(anlage);
        await m.LiesCommand.ExecuteAsync(null);
        Aenderung(m, "Low Batt").ZurueckCommand.Execute(null);
        Aenderung(m, "Solar Sell").GewolltCommand.Execute(null);
        m.Punkte[0].Abgehakt = true;
        _geraet.Register[117] = 10;

        await m.LiesCommand.ExecuteAsync(null);

        Assert.Equal("Ist so gewollt", Aenderung(m, "Solar Sell").Urteil);
        Assert.DoesNotContain(m.Aenderungen, a => a.Name == "Low Batt");
        Assert.True(m.Punkte[0].Abgehakt);
    }
}
