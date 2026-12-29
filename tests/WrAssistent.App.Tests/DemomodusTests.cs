using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using UglyToad.PdfPig;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class DemomodusTests : IDisposable
{
    private readonly Testumgebung _t = new(uhr: new Testuhr());

    private Demomodus Demo => new(_t.Ordner);

    public void Dispose() => _t.Dispose();

    // Ordner

    [Fact]
    public void Erst_ein_fertiger_Bau_schaltet_ein()
    {
        Assert.Throws<IOException>(() => Demo.Baue(pfad =>
        {
            Assert.False(Demo.IstAktiv);
            File.WriteAllText(pfad, "halb");
            throw new IOException("voll");
        }));

        Assert.False(Demo.IstAktiv);
        Assert.Empty(Reste());
    }

    [Fact]
    public void Scheitert_das_Zuruecksetzen_bleibt_die_bisherige_Demo()
    {
        Demo.Baue(pfad => File.WriteAllText(pfad, "alt"));

        Assert.Throws<IOException>(() => Demo.Baue(_ => throw new IOException("voll")));

        Assert.Equal("alt", File.ReadAllText(Demo.Pfad));
        Assert.Single(Reste());
    }

    [Fact]
    public void Start_raeumt_Reste_weg_und_bleibt_bei_den_echten_Daten()
    {
        foreach (var name in new[] { "demo-neu", "demo-weg-1" })
        {
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(_t.Ordner, name)).FullName, "daten.db"), "x");
        }

        _t.StarteNeu();

        Assert.False(_t.Haupt.IstDemo);
        Assert.Empty(Reste());
    }

    [Fact]
    public void Beschaedigte_Demo_fuehrt_zu_den_echten_Daten()
    {
        _t.Lege(name: "Echte Anlage");
        Demo.Baue(pfad => File.WriteAllText(pfad, "Das ist keine Datenbank, sondern irgendein Text."));

        _t.StarteNeu();

        Assert.False(_t.Haupt.IstDemo);
        Assert.Equal("Echte Anlage", Assert.Single(_t.Haupt.Anlagen).Name);
        Assert.Contains("Demo", _t.Haupt.Meldung);
        Assert.False(Demo.IstAktiv);
    }

    private string[] Reste() => Directory.GetDirectories(_t.Ordner, "demo*");

    // Wechsel

    [AvaloniaFact]
    public async Task Einschalten_und_beenden_laesst_die_echten_Daten_unveraendert()
    {
        _t.Lege(name: "Echte Anlage", kunde: _t.LegeKunde("Echter Kunde"));
        _t.StarteNeu();
        var fenster = _t.Zeige();
        fenster.Knopf("Einstellungen").Command!.Execute(null);
        Testumgebung.Ruhe();
        fenster.Knopf("Demo einschalten").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.False(Demo.IstAktiv);

        await Antworte("Einschalten");
        // Beim Wechsel ist die echte Datenbank zu und alles in der Datei. Ab hier darf sich nichts mehr ändern.
        var vorher = Abdruck();

        Assert.True(_t.Haupt.IstDemo);
        Assert.Contains(fenster.Texte(), x => x.StartsWith("Demo-Modus: Alle Namen", StringComparison.Ordinal));
        Assert.DoesNotContain("Echter Kunde", fenster.Texte());
        Assert.Contains("Familie Beispiel", fenster.Texte());
        _t.LegeKunde("In der Demo erfasst");
        _t.StarteNeu();
        Assert.True(_t.Haupt.IstDemo);
        Assert.Contains(_t.Haupt.Kunden, k => k.Name == "In der Demo erfasst");
        Assert.Equal(vorher, Abdruck());

        fenster = _t.Zeige();
        fenster.Knopf("Demo-Modus beenden").Command!.Execute(null);
        await Antworte("Beenden");

        Assert.False(_t.Haupt.IstDemo);
        Assert.Equal("Echter Kunde", Assert.Single(_t.Haupt.Kunden).Name);
        Assert.Equal("Echte Anlage", Assert.Single(_t.Haupt.Anlagen).Name);
        Assert.Empty(Reste());
        _t.Haupt.Dispose();
        Assert.Equal(vorher, Abdruck());
    }

    [AvaloniaFact]
    public async Task Zuruecksetzen_legt_die_Beispiele_neu_an()
    {
        await SchalteEin();
        _t.LegeKunde("In der Demo erfasst");

        _t.Haupt.OeffneBereich(BereichId.Einstellungen);
        Testumgebung.Ruhe();
        _t.Fenster!.Knopf("Demo-Daten zurücksetzen").Command!.Execute(null);
        await Antworte("Zurücksetzen");

        Assert.True(_t.Haupt.IstDemo);
        Assert.Equal(3, _t.Haupt.Kunden.Count);
        Assert.True(_t.Haupt.MeldungIstGut);
    }

    [AvaloniaFact]
    public async Task Backup_Passwort_der_Sitzung_ueberlebt_die_Demo()
    {
        using var t = new Testumgebung(tresor: new Sitzungstresor());
        t.Haupt.Backup.UebernimmSitzung("ein langes Passwort");
        t.Zeige();

        await Schalte(t, Demoschritt.Einschalten);
        Assert.Null(t.Haupt.Backup.Passwort);
        await Schalte(t, Demoschritt.Beenden);

        Assert.Equal("ein langes Passwort", t.Haupt.Backup.Passwort);
    }

    [AvaloniaFact]
    public async Task Scheitert_das_Einschalten_bleiben_die_echten_Daten_offen()
    {
        _t.LegeKunde("Echter Kunde");
        _t.Zeige();
        // Hier käme der Ordner für den Bau hin.
        File.WriteAllText(Path.Combine(_t.Ordner, "demo-neu"), "im Weg");

        await Schalte(_t, Demoschritt.Einschalten);

        Assert.False(_t.Haupt.IstDemo);
        Assert.Single(_t.Haupt.Kunden);
        Assert.Contains("nicht einschalten", _t.Haupt.Meldung);
        Assert.False(_t.Haupt.MeldungIstGut);
    }

    [AvaloniaFact]
    public void Waehrend_einer_Aenderung_am_Geraet_gibt_es_keinen_Wechsel()
    {
        _t.Zeige();
        _t.Haupt.Vorgang = new Vorgang("Eine Änderung läuft.");

        _t.Haupt.FrageDemo(Demoschritt.Einschalten);

        Assert.Null(_t.Haupt.Rueckfrage);
        Assert.NotNull(_t.Haupt.Meldung);
    }

    // Was in der Demo gesperrt ist

    [AvaloniaTheory]
    [InlineData(BereichId.Backup)]
    [InlineData(BereichId.Datenschutz)]
    [InlineData(BereichId.Update)]
    [InlineData(BereichId.Cloud)]
    public async Task Bereiche_mit_echten_Daten_sind_gesperrt(string bereich)
    {
        if (bereich == BereichId.Update && !_t.HatUpdate)
        {
            return;
        }

        await SchalteEin();
        _t.Haupt.OeffneBereich(bereich);
        Testumgebung.Ruhe();

        Assert.IsType<DemosperreModell>(_t.Haupt.Inhalt);
        Assert.Contains("Im Demo-Modus gesperrt", _t.Fenster!.Texte());
        Assert.Equal(0, _t.Updates.Gesucht);
    }

    [AvaloniaFact]
    public async Task Startseite_mahnt_nicht_und_niemand_kann_schreiben()
    {
        using var t = new Testumgebung(schutz: new Testschutz(Plattenschutz.NichtVerschluesselt));
        t.Zeige();
        await Schalte(t, Demoschritt.Einschalten);
        await t.Haupt.Schutz.Pruefe();
        Testumgebung.Ruhe();

        var namen = t.Fenster!.Sichtbar<Control>().Select(c => c.Name).ToList();
        Assert.DoesNotContain("Backupmahnung", namen);
        Assert.DoesNotContain("Schutzmahnung", namen);
        Assert.DoesNotContain("Sicherungstext", namen);
        t.Haupt.OeffneAnlage(t.Haupt.Anlagen[0].Anlage.Id);
        Assert.DoesNotContain(t.Haupt.Reiter, r => r.Id == "schreiben");
        Assert.False(t.Haupt.IstAngemeldet("schreiben"));
    }

    // Beispiele

    [AvaloniaFact]
    public async Task Beispiele_zeigen_jeden_Stand()
    {
        await SchalteEin();
        var d = _t.Haupt.Dienste;

        Assert.Equal(["Familie Beispiel", "Hof Vorlage", "Muster Holzbau AG"], _t.Haupt.Kunden.Select(k => k.Name).Order());
        Assert.All(_t.Haupt.Anlagen, a => Assert.NotNull(a.Kunde));
        Anlagenzeile Zeile(string name) => _t.Haupt.Anlagen.Single(a => a.Name == name);
        Assert.Equal(Anlagenstand.Fertig, Zeile("Haus Beispiel").Einordnung);
        Assert.Equal(Anlagenstand.InArbeit, Zeile("Werkstatt Muster").Einordnung);
        Assert.Equal(Anlagenstand.PruefungOffen, Zeile("Wohnhaus Vorlage").Einordnung);
        Assert.Equal("3 Vorschläge offen", Pruefstand.Text(d, Zeile("Wohnhaus Vorlage").Anlage));
        Assert.True(((StartModell)_t.Haupt.Inhalt!).HatFaellige);

        var protokoll = Assert.Single(d.Verlauf.Alle(), e => e.Art == Verlaufsart.Einstellprotokoll);
        Assert.StartsWith("DEMO_", protokoll.Dateiname);
        using var pdf = PdfDocument.Open(d.Verlauf.Pdf(protokoll.Id)!);
        Assert.All(pdf.GetPages(), s => Assert.Contains("DEMO", s.Text));
    }

    [AvaloniaFact]
    public async Task Jede_Anlage_hat_ein_simuliertes_Geraet()
    {
        await SchalteEin();
        foreach (var anlage in _t.Haupt.Anlagen.Select(a => a.Anlage).ToList())
        {
            _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Auslesen);
            var m = (AuslesenModell)_t.Haupt.Inhalt!;
            await m.SucheCommand.ExecuteAsync(null);

            Assert.True(m.HatZeilen, anlage.Name);
            Assert.Null(m.Hilfe);
            Assert.Null(m.Seriennummerwarnung);
            Assert.StartsWith("DEMO", m.Testbericht);

            // Mit der gemerkten Verbindung gehen auch die anderen Ansichten.
            _t.Haupt.OeffneReiter(ReiterId.Geraeteinfo);
            var info = (GeraeteinfoModell)_t.Haupt.Inhalt!;
            await info.Lauf;
            Assert.True(info.HatWerte);
        }
    }

    [AvaloniaFact]
    public async Task Live_laeuft_beim_fertigen_Beispiel_ohne_Suche()
    {
        await SchalteEin();
        _t.Haupt.OeffneAnlage(_t.Haupt.Anlagen.Single(a => a.Name == "Haus Beispiel").Anlage.Id, ReiterId.Live);
        var live = (LiveModell)_t.Haupt.Inhalt!;

        await Bis(() => live.HatWerte);
    }

    private async Task SchalteEin()
    {
        _t.Zeige();
        await Schalte(_t, Demoschritt.Einschalten);
        Assert.True(_t.Haupt.IstDemo, _t.Haupt.Meldung);
    }

    internal static Task Schalte(Testumgebung t, Demoschritt schritt)
    {
        t.Haupt.FrageDemo(schritt);
        return Bestaetige(t);
    }

    private Task Antworte(string ja)
    {
        Assert.Equal(ja, _t.Haupt.Rueckfrage!.JaText);
        return Bestaetige(_t);
    }

    private static async Task Bestaetige(Testumgebung t)
    {
        var vorher = t.Haupt;
        vorher.Rueckfrage!.Ja.Execute(null);
        await Bis(() => t.Fenster!.DataContext is HauptModell neu && neu != vorher);
        t.Uebernimm();
        Testumgebung.Ruhe();
    }

    // Unter Windows dauert es auf den Rechnern von GitHub manchmal länger als 10 Sekunden.
    private static async Task Bis(Func<bool> erreicht)
    {
        for (var i = 0; i < 1200 && !erreicht(); i++)
        {
            Testumgebung.Ruhe();
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.True(erreicht());
    }

    // Alle echten Dateien mit Inhalt, ohne die Demo.
    private string Abdruck() => string.Join('\n', Directory.GetFiles(_t.Ordner, "*", SearchOption.AllDirectories)
        .Where(p => !Path.GetRelativePath(_t.Ordner, p).StartsWith("demo", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(p => $"{Path.GetRelativePath(_t.Ordner, p)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))}"));
}
