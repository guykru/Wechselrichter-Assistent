using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Attrappe;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class FirmwareTests : IDisposable
{
    private const string Main = "2005-1128-1807";
    private const string Hmi = "1001-C047";

    private static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    private readonly Testumgebung _t = new(uhr: new Testuhr());

    public void Dispose() => _t.Dispose();

    private static Anlage Anlage(string typ = "", string nummer = "TEST000001") =>
        new(Guid.NewGuid(), "Haus Beispiel", "Meilen", Anlagenart.Bestand, Fuenfzehn, typ, nummer, "", default);

    private static Firmwarestand Stand(Anlage a, string main = Main, string hmi = Hmi, string nummer = "TEST000001") =>
        new(a.Id, "lv-15", nummer, main, hmi, default);

    private static Firmwarefreigabe Freigabe(string typ = "", string main = Main, string hmi = "", string modell = "lv-15") =>
        new(modell, typ, main, hmi, "E-Mail von Deye", default);

    // Alles erfunden: je eine Anlage pro Lage.
    internal static void LegeBeispiele(Testumgebung t)
    {
        var d = t.Haupt.Dienste;
        Neue("Haus Beispiel", "Familie Beispiel", Fuenfzehn, "SUN-15K-SG05LP3-EU-SM2", "TEST000001", "2005-1127-1807");
        Neue("Scheune", "Hof Vorlage", Fuenfzehn, "", "TEST000002", Main);
        Neue("Werkstatt Muster", "Muster Holzbau AG", new("hv-30", "hv-5", 8, 28000, 0.92m, false, false), "", "TEST000003", Main);
        Neue("Ferienhaus", "Familie Muster", Testumgebung.Zwoelf, "", "", null);
        d.Firmware.Speichere(Freigabe() with { Zeit = d.Jetzt });
        d.Firmware.Speichere(Freigabe("SUN-15K-SG05LP3-EU-SM2", hmi: Hmi) with { Zeit = d.Jetzt });

        void Neue(string name, string kunde, Eckdaten eckdaten, string typ, string nummer, string? main)
        {
            var anlage = t.Lege(eckdaten, name, Anlagenart.Bestand, kunde: t.LegeKunde(kunde))
                with { Geraetetyp = typ, Seriennummer = nummer };
            t.Speicher.Speichere(anlage);
            if (main is not null)
            {
                d.Firmware.Merke(new Firmwarestand(anlage.Id, eckdaten.ModellId, nummer, main, Hmi, d.Jetzt));
            }
        }
    }

    private FirmwareModell Oeffne()
    {
        _t.Haupt.OeffneFirmware();
        return (FirmwareModell)_t.Haupt.Inhalt!;
    }

    // Vergleich

    [Theory]
    [InlineData("", "MAIN 2005-1130-1807, HMI 1001-C047, gelesen am 28.12.2026")]
    [InlineData("Protokoll 1.5, Haupt 2005-1128, Kommunikation 1001-C047",
        "MAIN 2005-1130-1807, HMI 1001-C047, gelesen am 28.12.2026")]
    [InlineData("von Hand", "von Hand; MAIN 2005-1130-1807, HMI 1001-C047, gelesen am 28.12.2026")]
    public void Protokoll_und_Pruefbericht_nennen_die_zuletzt_gelesene_Firmware(string eingetragen, string erwartet)
    {
        var anlage = _t.Lege() with { Seriennummer = "TEST000001", Firmware = eingetragen };
        _t.Speicher.Speichere(anlage);
        _t.Haupt.Dienste.Firmware.Merke(new Firmwarestand(anlage.Id, "lv-12", "TEST000001", "2005-1130-1807",
            "1001-C047", new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal(erwartet, Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id).Anlage.Firmware);

        // Nach einem Gerätetausch gilt der alte Stand nicht mehr.
        _t.Speicher.Speichere(anlage with { Seriennummer = "TEST000002" });
        Assert.Equal(eingetragen, Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id).Anlage.Firmware);
    }

    [Fact]
    public void Gleich_oder_anders()
    {
        var a = Anlage();
        Assert.Equal(Firmwarelage.StimmtUeberein, Firmwarevergleich.Beurteile(a, Stand(a), [Freigabe(hmi: Hmi)]).Lage);
        Assert.Equal(Firmwarelage.StimmtUeberein, Firmwarevergleich.Beurteile(a, Stand(a), [Freigabe()]).Lage);

        var urteil = Firmwarevergleich.Beurteile(a, Stand(a), [Freigabe(main: "2005-1130-1807", hmi: "1001-C050")]);
        Assert.Equal(new Firmwareurteil(Firmwarelage.UpdatePruefen,
            "Update prüfen. Bestätigt ist MAIN 2005-1130-1807 und HMI 1001-C050."), urteil);
    }

    [Fact]
    public void Ohne_Stand_oder_Freigabe_kein_Vergleich()
    {
        var a = Anlage();
        Assert.Equal(Firmwarelage.NichtGelesen, Firmwarevergleich.Beurteile(a, null, [Freigabe()]).Lage);
        Assert.Equal(Firmwarelage.OhneVergleich, Firmwarevergleich.Beurteile(a, Stand(a), []).Lage);
        Assert.Equal(Firmwarelage.OhneVergleich, Firmwarevergleich.Beurteile(a, Stand(a), [Freigabe(modell: "lv-12")]).Lage);
    }

    [Fact]
    public void Der_Stand_eines_ersetzten_Geraets_zaehlt_nicht()
    {
        var a = Anlage(nummer: "TEST000009");
        Assert.Equal(Firmwarelage.NichtGelesen, Firmwarevergleich.Beurteile(a, Stand(a), [Freigabe()]).Lage);
    }

    [Fact]
    public void Die_genaue_Bezeichnung_geht_vor()
    {
        Firmwarefreigabe[] beide = [Freigabe(main: "2005-1130-1807"), Freigabe("SUN-15K-SG05LP3-EU")];
        var genau = Anlage("sun 15k sg05lp3 eu");
        var anderes = Anlage("SUN-15K-SG04LP3-EU");
        var ohne = Anlage();

        Assert.Equal(Firmwarelage.StimmtUeberein, Firmwarevergleich.Beurteile(genau, Stand(genau), beide).Lage);
        Assert.Equal(Firmwarelage.UpdatePruefen, Firmwarevergleich.Beurteile(anderes, Stand(anderes), beide).Lage);
        Assert.Equal(Firmwarelage.OhneVergleich, Firmwarevergleich.Beurteile(anderes, Stand(anderes), beide[1..]).Lage);
        Assert.Contains("fehlt die Bezeichnung", Firmwarevergleich.Beurteile(ohne, Stand(ohne), beide[1..]).Text);
    }

    // Merken

    [Fact]
    public async Task Geraeteinfo_merkt_sich_die_Firmware()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        var anlage = _t.Oeffne(_t.Lege(Fuenfzehn));
        _t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        _t.Haupt.Dienste.Firmware.Speichere(Freigabe(main: "2005-1130-1807"));
        using var m = new GeraeteinfoModell(_t.Haupt, anlage, AuslesenModellTests.Zugang(modbus: geraet));
        await m.Lauf;

        Assert.True(m.FirmwareWarnt);
        Assert.Equal(new Firmwarestand(anlage.Id, "lv-15", "TEST000001", Main, Hmi, _t.Haupt.Dienste.Jetzt),
            _t.Haupt.Dienste.Firmware.Staende()[anlage.Id]);
        Assert.All(geraet.Anfragen, a => Assert.Equal(3, a[0]));

        m.ZurFirmwareCommand.Execute(null);
        Assert.IsType<FirmwareModell>(_t.Haupt.Inhalt);
    }

    [Fact]
    public async Task Ein_fremdes_Geraet_wird_nicht_gemerkt()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        var anlage = _t.Lege(Fuenfzehn) with { Seriennummer = "TEST000002" };
        _t.Speicher.Speichere(anlage);
        _t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        using var m = new GeraeteinfoModell(_t.Haupt, _t.Oeffne(anlage), AuslesenModellTests.Zugang(modbus: geraet));
        await m.Lauf;

        Assert.True(m.HatWerte);
        Assert.Null(m.Firmware);
        Assert.Empty(_t.Haupt.Dienste.Firmware.Staende());
    }

    // Seite

    [Fact]
    public void Das_Dringendste_steht_zuoberst()
    {
        LegeBeispiele(_t);
        var m = Oeffne();

        Assert.Equal(["Haus Beispiel", "Werkstatt Muster", "Scheune", "Ferienhaus"], m.Zeilen.Select(z => z.Name));
        Assert.Equal("1 Update prüfen, 1 stimmt überein, 1 ohne Vergleich, 1 nicht gelesen", m.Zusammenfassung);

        m.AlleKundenCommand.Execute(null);
        Assert.Equal("Firmware, 1 prüfen", ((StartModell)_t.Haupt.Inhalt!).FirmwareText);
    }

    [Fact]
    public void Eintragen_verlangt_Modell_Version_und_Quelle()
    {
        var m = Oeffne();
        m.EintragenCommand.Execute(null);
        Assert.Null(m.Ungespeichert);

        m.SpeichernCommand.Execute(null);
        Assert.Contains("Modell", m.Fehler);
        m.Modell = m.Modelle.Single(x => x.Id == "lv-15");
        m.Main = "2005-1128";
        m.SpeichernCommand.Execute(null);
        Assert.Contains("MAIN", m.Fehler);
        m.Main = " 2005 1128 1807";
        m.Hmi = "1001";
        m.SpeichernCommand.Execute(null);
        Assert.Contains("HMI", m.Fehler);
        m.Hmi = "1001-c047";
        m.SpeichernCommand.Execute(null);
        Assert.Contains("woher", m.Fehler);
        Assert.NotNull(m.Ungespeichert);
        m.Quelle = "E-Mail von Deye";
        m.SpeichernCommand.Execute(null);

        Assert.Null(m.Fehler);
        Assert.Null(m.Ungespeichert);
        Assert.Equal($"MAIN {Main}, HMI {Hmi}", Assert.Single(m.Freigaben).Version);
    }

    [Fact]
    public void Aendern_doppelt_eintragen_und_loeschen()
    {
        _t.Haupt.Dienste.Firmware.Speichere(Freigabe());
        var m = Oeffne();
        m.Freigaben[0].Aendere.Execute(null);
        Assert.Equal((Main, "E-Mail von Deye"), (m.Main, m.Quelle));
        Assert.Null(m.Ungespeichert);
        m.Main = "2005-1130-1807";
        m.SpeichernCommand.Execute(null);
        Assert.Equal("MAIN 2005-1130-1807", Assert.Single(m.Freigaben).Version);

        m.EintragenCommand.Execute(null);
        (m.Modell, m.Main, m.Quelle) = (m.Modelle.Single(x => x.Id == "lv-15"), Main, "x");
        m.SpeichernCommand.Execute(null);
        Assert.Contains("schon einen Eintrag", m.Fehler);

        m.Freigaben[0].Loesche.Execute(null);
        Assert.Single(m.Freigaben);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        Assert.Empty(m.Freigaben);
    }

    // Anfrage

    private Supportanfrage Frage(string name = "Haus Beispiel")
    {
        LegeBeispiele(_t);
        _t.Haupt.Dienste.Firma.Speichere(new Firma("Muster Solar AG", "", "000 000 00 00", null));
        var m = Oeffne();
        m.Zeilen.Single(z => z.Name == name).Frage.Execute(null);
        return m.Anfrage!;
    }

    [Fact]
    public void Die_Anfrage_nennt_das_Geraet_und_nie_den_Kunden()
    {
        var a = Frage();
        Assert.Equal("Firmware inquiry, SN TEST000001", a.Betreff);
        Assert.Null(a.Hinweis);
        foreach (var sprache in a.Sprachen)
        {
            sprache.Gewaehlt = true;
            Assert.All(["SUN-15K-SG05LP3-EU-SM2", "TEST000001", "2005-1127-1807", Hmi, "Muster Solar AG"],
                t => Assert.Contains(t, a.Text));
            Assert.All(["Familie Beispiel", "Haus Beispiel", "Meilen", "Musterweg"], t => Assert.DoesNotContain(t, a.Text));
        }

        Assert.StartsWith("Guten Tag", a.Text);
        Assert.False(a.IstGeaendert);
    }

    [Fact]
    public void Ohne_Stand_und_Nummer_sagt_sie_was_fehlt()
    {
        var a = Frage("Ferienhaus");
        Assert.Contains("Seriennummer fehlt", a.Hinweis);
        Assert.Contains("noch nicht gelesen", a.Hinweis);
        Assert.Contains("12 kW, low voltage battery", a.Text);
        Assert.Contains("Serial number: ___", a.Text);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public async Task Das_Mailprogramm_bekommt_den_ganzen_Text(string sprache)
    {
        var dialoge = new Testdialoge();
        _t.Haupt.Dialoge = dialoge;
        var a = Frage();
        a.Sprachen.Single(s => s.Id == sprache).Gewaehlt = true;
        await a.EmailOeffnenCommand.ExecuteAsync(null);

        Assert.Null(a.Fehler);
        Assert.StartsWith("mailto:service@deye.com.cn?subject=", dialoge.Geoeffnet);
        var text = Uri.UnescapeDataString(dialoge.Geoeffnet!.Split("&body=")[1]);
        Assert.Equal(a.Text, text.ReplaceLineEndings("\n"));
        Assert.Contains("schicke sie dort selbst ab", a.Erledigt);
    }

    [Fact]
    public async Task Klare_Meldung_wenn_es_nicht_geht_und_die_Adresse_bleibt()
    {
        var dialoge = new Testdialoge { HatProgramm = false };
        _t.Haupt.Dialoge = dialoge;
        var a = Frage();
        await a.EmailOeffnenCommand.ExecuteAsync(null);
        Assert.Contains("kein E-Mail-Programm", a.Fehler);
        Assert.Null(a.Erledigt);

        dialoge.HatProgramm = true;
        foreach (var falsch in new[] { "", "deye", "a@b.ch?cc=x@y.ch", "a@b.ch,c@d.ch" })
        {
            a.Adresse = falsch;
            await a.EmailOeffnenCommand.ExecuteAsync(null);
            Assert.Contains("E-Mail-Adresse", a.Fehler);
            Assert.Null(dialoge.Geoeffnet);
        }

        a.Adresse = "support@example.com";
        a.Text = new string('ä', 1000);
        await a.EmailOeffnenCommand.ExecuteAsync(null);
        Assert.Contains("zu lang", a.Fehler);

        a.Text = "kurz";
        await a.EmailOeffnenCommand.ExecuteAsync(null);
        Assert.Null(a.Fehler);
        Assert.Equal("support@example.com", new Supportanfrage(_t.Haupt, Anlage(), null, () => { }).Adresse);
    }

    [Fact]
    public async Task Kopieren_und_Warnung_vor_verlorenem_Text()
    {
        var dialoge = new Testdialoge();
        _t.Haupt.Dialoge = dialoge;
        var a = Frage();
        a.Text += "\nPS";
        Assert.NotNull(((FirmwareModell)_t.Haupt.Inhalt!).Ungespeichert);

        // Beim Umschalten bleibt, was geändert ist.
        a.Sprachen[1].Gewaehlt = true;
        a.Sprachen[0].Gewaehlt = true;
        await a.KopierenCommand.ExecuteAsync(null);
        Assert.EndsWith("PS", dialoge.Kopiert);
        Assert.Null(((FirmwareModell)_t.Haupt.Inhalt!).Ungespeichert);

        a.SchliessenCommand.Execute(null);
        Assert.False(((FirmwareModell)_t.Haupt.Inhalt!).HatAnfrage);
    }

    [Fact]
    public async Task Eine_gesperrte_Zwischenablage_beendet_nichts()
    {
        _t.Haupt.Dialoge = new Testdialoge { Defekt = true };
        var a = Frage();
        await a.KopierenCommand.ExecuteAsync(null);
        Assert.Contains("nicht kopiert", a.Fehler);
    }

    [Fact]
    public async Task In_der_Demo_geht_keine_Mail_auf()
    {
        new Demomodus(_t.Ordner).Baue(p => Demodaten.LegeAn(p, _t.Haupt.Dienste.Modul, _t.Haupt.Dienste.Uhr));
        _t.StarteNeu();
        var dialoge = new Testdialoge();
        _t.Haupt.Dialoge = dialoge;
        var m = Oeffne();
        Assert.Equal(Firmwarelage.UpdatePruefen, m.Zeilen[0].Urteil.Lage);

        m.Zeilen[0].Frage.Execute(null);
        await m.Anfrage!.EmailOeffnenCommand.ExecuteAsync(null);
        Assert.Null(dialoge.Geoeffnet);
        Assert.Contains("Demo", m.Anfrage.Fehler);
        Assert.StartsWith("DEMO", m.Anfrage.Text);

        // Das simulierte Gerät meldet dieselbe Version, die in der Übersicht steht.
        m.Zeilen[0].Oeffne.Execute(null);
        var info = (GeraeteinfoModell)_t.Haupt.Inhalt!;
        await info.Lauf;
        Assert.Contains(info.Gruppen.SelectMany(g => g.Zeilen), z => z.Wert == Demogeraet.Main);
        Assert.Contains(info.Gruppen.SelectMany(g => g.Zeilen), z => z.Wert == Demogeraet.Hmi);
    }

    [AvaloniaFact]
    public void Von_der_Startseite_bis_zur_Anfrage()
    {
        LegeBeispiele(_t);
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        var fenster = _t.Zeige();
        fenster.Finde<Button>("Firmware").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains($"MAIN {Main}", fenster.Texte());
        Assert.DoesNotContain(fenster.Sichtbar<TextBox>(), b => b.Name == "Anfragetext");

        fenster.Sichtbar<Button>().First(k => k.Content as string == "Deye anfragen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("TEST000001", fenster.Finde<TextBox>("Anfragetext").Text);
    }
}
