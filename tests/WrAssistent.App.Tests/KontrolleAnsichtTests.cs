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

// Die Jahreskontrolle mit echtem Fenster gegen ein nachgebautes Gerät.
public sealed class KontrolleAnsichtTests
{
    private static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    [AvaloniaTheory]
    [InlineData(1360, 900, false)]
    [InlineData(1024, 640, false)]
    [InlineData(1360, 900, true)]
    [InlineData(1024, 640, true)]
    public async Task Kontrolle_vom_Auslesen_bis_zum_Bericht(int breite, int hoehe, bool dunkel)
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        geraet.Register[117] = 35;
        geraet.Register[145] = 1;
        geraet.Register[557] = 4;
        using var t = new Testumgebung(uhr: new Testuhr(), zugang: AuslesenModellTests.Zugang(modbus: geraet));
        var dialoge = new Testdialoge { Pdf = Path.Combine(t.Ordner, "kontrolle.pdf") };
        t.Haupt.Dialoge = dialoge;
        t.Haupt.SpeichereLaptop(l => l with { Dunkel = dunkel, Schrift = dunkel && breite < 1100 ? Schriftgroesse.SehrGross : l.Schrift });
        var anlage = t.Lege(Fuenfzehn, kunde: t.LegeKunde());
        t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        foreach (var (id, wert) in new[] { ("batterie.schwach", "10"), ("solarverkauf", "aus"), ("batterie.kapazitaet", "400") })
        {
            t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, id, wert, t.Haupt.Dienste.Jetzt.AddYears(-1), Herkunft.Ausgelesen));
        }

        t.Oeffne(anlage);
        t.Haupt.OeffneReiter(ReiterId.Kontrolle);
        var fenster = t.Zeige(breite, hoehe);
        var zusatz = dunkel ? "-dunkel" : "";
        var modell = (KontrolleModell)t.Haupt.Inhalt!;
        Assert.Contains("Noch keine Kontrolle.", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "kontrolle-start" + zusatz);

        fenster.Finde<Button>("Starten").Command!.Execute(null);
        await LeseansichtenTests.Bis(() => modell.ZeigtErgebnis && !modell.Liest);

        Assert.Contains("2 Einstellungen sind anders", fenster.Texte());
        Assert.Contains("1 Fehler", fenster.Texte());
        Assert.Contains("Diese Seite liest nur und stellt nichts am Gerät um.", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "kontrolle-ergebnis" + zusatz);

        modell.Aenderungen[0].ZurueckCommand.Execute(null);
        modell.Aenderungen[1].GewolltCommand.Execute(null);
        modell.Punkte[0].Abgehakt = true;
        fenster.Finde<Button>("VergleichSchalter").Command!.Execute(null);
        fenster.Finde<Button>("PunkteAendern").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Ist so gewollt", fenster.Texte());
        Assert.Contains("Kein früherer Wert", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "kontrolle-beurteilt" + zusatz);

        fenster.Finde<Button>("ZumAbschluss").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("In einem Jahr erinnern, am 15.06.2027", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "kontrolle-abschluss" + zusatz);

        fenster.Finde<Button>("Abschliessen").Command!.Execute(null);
        await LeseansichtenTests.Bis(() => modell.Abgeschlossen is not null);

        Assert.True(File.Exists(dialoge.Pdf));
        Assert.Contains("Letzte Kontrolle am 15.06.2026.", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "kontrolle-fertig" + zusatz);
    }

    [AvaloniaFact]
    public async Task Passt_das_Geraet_nicht_zur_Anlage_sagt_die_Seite_warum()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.MitInfo());
        using var t = new Testumgebung(uhr: new Testuhr(), zugang: AuslesenModellTests.Zugang(modbus: geraet));
        var anlage = t.Lege(Testumgebung.Zwoelf);
        t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        t.Oeffne(anlage);
        t.Haupt.OeffneReiter(ReiterId.Kontrolle);
        var fenster = t.Zeige(1024, 640);
        var modell = (KontrolleModell)t.Haupt.Inhalt!;

        fenster.Finde<Button>("Starten").Command!.Execute(null);
        await LeseansichtenTests.Bis(() => modell.Sperre is not null && !modell.Liest);

        Assert.Contains(fenster.Texte(), text => text.Contains("Kläre das zuerst unter «Gerät auslesen»."));
        LeseansichtenTests.Halte(fenster, "kontrolle-sperre");
    }

    [AvaloniaFact]
    public void Ohne_bekanntes_Geraet_fuehrt_die_Seite_zum_Auslesen()
    {
        using var t = new Testumgebung(uhr: new Testuhr());
        t.Oeffne(t.Lege(Fuenfzehn));
        t.Haupt.OeffneReiter(ReiterId.Kontrolle);
        var fenster = t.Zeige(1024, 640);

        Assert.Contains("Noch kein Gerät verbunden", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "kontrolle-ohne-geraet");
        fenster.Finde<Button>("ZumAuslesen").Command!.Execute(null);
        Assert.IsType<AuslesenModell>(t.Haupt.Inhalt);
    }

    // Im Demo-Modus geht nichts ins Netz. Das 12-kW-Gerät dort ist am Display nicht abgeglichen, also kein Vergleich.
    [AvaloniaFact]
    public async Task Im_Demo_Modus_laeuft_die_Kontrolle_gegen_das_simulierte_Geraet()
    {
        using var t = new Testumgebung(uhr: new Testuhr());
        new Demomodus(t.Ordner).Baue(p => Demodaten.LegeAn(p, t.Haupt.Dienste.Modul, t.Haupt.Dienste.Uhr));
        t.StarteNeu();
        t.Haupt.OeffneAnlage(t.Haupt.Anlagen.Single(a => a.Name == "Haus Beispiel").Anlage.Id, ReiterId.Kontrolle);
        var fenster = t.Zeige(1360, 900);
        var modell = (KontrolleModell)t.Haupt.Inhalt!;

        fenster.Finde<Button>("Starten").Command!.Execute(null);
        await LeseansichtenTests.Bis(() => modell.ZeigtErgebnis && !modell.Liest);

        Assert.NotNull(modell.OhneVergleich);
        Assert.Empty(modell.Aenderungen);
        Assert.NotEmpty(modell.Zaehler);
        LeseansichtenTests.Halte(fenster, "kontrolle-demo");
    }
}
