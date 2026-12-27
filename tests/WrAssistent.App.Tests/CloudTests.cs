using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Cloud;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

public sealed class CloudTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    private Testcloud Deye => _t.Cloud[0];

    private static Cloudanlage Anlage(long id, string name = "Haus Beispiel", string eigentuemer = "Familie Beispiel",
        string telefon = "000 000 00 01", string adresse = "Musterweg 1, 8706 Meilen") =>
        new(id, name, eigentuemer, telefon, adresse, 678, 56, Cloudzustand.Verbunden,
            new DateTimeOffset(2026, 12, 27, 10, 0, 0, TimeSpan.Zero));

    private Cloudkonto Oeffne(int nummer = 0)
    {
        _t.Haupt.OeffneBereich(BereichId.Cloud);
        return Assert.IsType<CloudModell>(_t.Haupt.Inhalt).Konten[nummer];
    }

    private static async Task MeldeAn(Cloudkonto konto)
    {
        (konto.AppId, konto.AppSecret, konto.Benutzer, konto.Passwort) = (" app ", "geheim", "ich@example.com", " Passwort ");
        await konto.AnmeldenCommand.ExecuteAsync(null);
    }

    private async Task<Cloudkonto> Angemeldet(params Cloudanlage[] anlagen)
    {
        Deye.Bestand.AddRange(anlagen);
        var konto = Oeffne();
        await MeldeAn(konto);
        Assert.Null(konto.Fehler);
        return konto;
    }

    // Nach dem Übernehmen baut der Rahmen die Seite neu.
    private Cloudkonto Offen => ((CloudModell)_t.Haupt.Inhalt!).Konten[0];

    [AvaloniaFact]
    public void Ohne_Klick_geht_die_App_nie_ins_Internet()
    {
        _t.Zeige();
        var konto = Oeffne();
        Testumgebung.Ruhe();
        Assert.True(konto.ZeigtAnmeldung);
        Assert.All(_t.Cloud, c => Assert.Empty(c.Aufrufe));
    }

    [Fact]
    public async Task Anmelden_ruft_gleich_die_Anlagen_ab_und_vergisst_das_Passwort()
    {
        var konto = await Angemeldet(Anlage(1));

        Assert.True(konto.IstAngemeldet);
        Assert.Equal("", konto.Passwort);
        Assert.Equal(new Cloudanmeldung("app", "geheim", "ich@example.com", " Passwort "), Deye.Anmeldung);
        Assert.Equal("Muster Solar AG", konto.Firmenname);
        var zeile = Assert.Single(konto.Zeilen);
        Assert.Equal(("Haus Beispiel", "Solar 678 W, Batterie 56 %", "Verbunden"), (zeile.Name, zeile.Werte, zeile.Zustand));
        Assert.StartsWith("1 Anlage, abgerufen am ", konto.Listenstand);
        Assert.Empty(_t.Cloud[1].Aufrufe);
    }

    [Fact]
    public async Task Fehlende_Angaben_werden_genannt_und_nichts_gesendet()
    {
        var konto = Oeffne();
        konto.AppId = "app";
        await konto.AnmeldenCommand.ExecuteAsync(null);
        Assert.Equal("Es fehlt noch: AppSecret, E-Mail oder Benutzername, Passwort.", konto.Fehler);
        Assert.Empty(Deye.Aufrufe);
    }

    [Fact]
    public async Task Bei_mehreren_Firmen_waehlt_der_Installateur()
    {
        Deye.Firmen = [new Cloudfirma(1, "Eins"), new Cloudfirma(2, "Zwei")];
        var konto = Oeffne();
        await MeldeAn(konto);
        Assert.False(konto.IstAngemeldet);
        Assert.True(konto.HatFirmenwahl);
        await konto.AnmeldenCommand.ExecuteAsync(null);
        Assert.Equal("Wähle zuerst die Firma.", konto.Fehler);

        konto.Firma = konto.Firmen[1];
        await konto.AnmeldenCommand.ExecuteAsync(null);

        Assert.True(konto.IstAngemeldet);
        Assert.Equal("Zwei", konto.Firmenname);
    }

    [Fact]
    public async Task Die_Liste_bleibt_beim_Verlassen_der_Seite_ohne_neue_Abfrage()
    {
        await Angemeldet(Anlage(1));
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        var konto = Oeffne();
        Assert.Single(konto.Zeilen);
        Assert.Equal(["MeldeAn", "Anlagen"], Deye.Aufrufe);
    }

    [Fact]
    public async Task Uebernehmen_legt_Kunde_und_Anlage_an_und_laesst_die_Eckdaten_offen()
    {
        Deye.Geraete[1] = ["2212228299"];
        var konto = await Angemeldet(Anlage(1));
        Assert.False(konto.UebernehmenCommand.CanExecute(null));
        konto.Zeilen[0].Gewaehlt = true;
        Assert.Equal("1 Anlage übernehmen", konto.UebernehmenText);

        await konto.UebernehmenCommand.ExecuteAsync(null);

        var kunde = Assert.Single(_t.Haupt.Kunden);
        Assert.Equal(("Familie Beispiel", "Musterweg 1, 8706 Meilen", "000 000 00 01"), (kunde.Name, kunde.Adresse, kunde.Telefon));
        var anlage = Assert.Single(_t.Haupt.Anlagen);
        Assert.Equal(kunde, anlage.Kunde);
        Assert.Equal(("Haus Beispiel", "2212228299", Anlagenart.Bestand), (anlage.Name, anlage.Anlage.Seriennummer, anlage.Anlage.Art));
        Assert.Equal(Auswahl.Leer, anlage.Anlage.Eckdaten);
        Assert.True(_t.Haupt.MeldungIstGut);
        Assert.StartsWith("1 Anlage übernommen, 1 neuer Kunde.", _t.Haupt.Meldung);

        // Danach ist sie erkannt, auch nach einem neuen Abruf.
        await Offen.AbrufenCommand.ExecuteAsync(null);
        var zeile = Assert.Single(Offen.Zeilen);
        Assert.True(zeile.IstInApp);
        Offen.AlleWaehlenCommand.Execute(null);
        Assert.False(Offen.KannUebernehmen);
        zeile.OeffneCommand!.Execute(null);
        Assert.Equal(anlage.Anlage.Id, _t.Haupt.Gewaehlt!.Id);
    }

    [Fact]
    public async Task Gleicher_Name_und_gleiches_Telefon_ergeben_einen_Kunden_sonst_zwei()
    {
        var konto = await Angemeldet(Anlage(1, "Haus"), Anlage(2, "Scheune", " familie beispiel "),
            Anlage(3, "Werkstatt", telefon: "000 000 00 09"));
        konto.AlleWaehlenCommand.Execute(null);
        Assert.Equal("Keine auswählen", konto.AlleText);

        await konto.UebernehmenCommand.ExecuteAsync(null);

        Assert.Equal(2, _t.Haupt.Kunden.Count);
        Assert.Equal(3, _t.Haupt.Anlagen.Count);
    }

    [Fact]
    public async Task Ein_Kunde_der_App_mit_diesem_Namen_ist_vorgewaehlt_zwei_nicht()
    {
        var bekannt = _t.LegeKunde("Familie Beispiel");
        _t.LegeKunde("Müller", "Aweg 1");
        _t.LegeKunde("Müller", "Bweg 1");
        var konto = await Angemeldet(Anlage(1, "A"), Anlage(2, "B", "Müller"), Anlage(3, "C", ""));

        Assert.Equal([bekannt.Id, null, null], konto.Zeilen.Select(z => z.Kunde!.Id));
        Assert.Equal("C", konto.Zeilen[2].KundenName);

        konto.Zeilen[0].Gewaehlt = true;
        Assert.False(konto.Zeilen[0].ZeigtName);
        await konto.UebernehmenCommand.ExecuteAsync(null);
        Assert.Equal(bekannt, Assert.Single(_t.Haupt.Anlagen).Kunde);
        Assert.Equal(3, _t.Haupt.Kunden.Count);
    }

    [Fact]
    public async Task Eine_bekannte_Seriennummer_wird_nur_verknuepft()
    {
        var kunde = _t.LegeKunde("Jemand");
        var da = _t.Lege(kunde: kunde) with { Seriennummer = "abc1" };
        _t.Speicher.Speichere(da);
        Deye.Geraete[1] = ["ABC1"];
        Deye.Geraete[2] = ["neu"];
        Deye.Geraete[3] = ["NEU"];
        var konto = await Angemeldet(Anlage(1, "A"), Anlage(2, "B"), Anlage(3, "C"));
        konto.AlleWaehlenCommand.Execute(null);

        await konto.UebernehmenCommand.ExecuteAsync(null);

        Assert.Equal(2, _t.Haupt.Anlagen.Count);
        Assert.Equal(da, _t.Haupt.Anlagen.Single(z => z.Anlage.Id == da.Id).Anlage);
        Assert.All(Offen.Zeilen, z => Assert.True(z.IstInApp));
        Assert.Contains("2 Anlagen mit bekannter Seriennummer verknüpft", _t.Haupt.Meldung);
    }

    [Fact]
    public async Task Bei_mehreren_Wechselrichtern_bleibt_die_Seriennummer_leer()
    {
        Deye.Geraete[1] = ["eins", "zwei"];
        var konto = await Angemeldet(Anlage(1));
        konto.Zeilen[0].Gewaehlt = true;
        await konto.UebernehmenCommand.ExecuteAsync(null);
        Assert.Equal("", Assert.Single(_t.Haupt.Anlagen).Anlage.Seriennummer);
        Assert.Contains("Mehrere Wechselrichter bei «Haus Beispiel»", _t.Haupt.Meldung);
    }

    [Fact]
    public async Task Ein_leerer_Kundenname_haelt_die_Uebernahme_auf()
    {
        var konto = await Angemeldet(Anlage(1));
        (konto.Zeilen[0].Gewaehlt, konto.Zeilen[0].KundenName) = (true, " ");
        await konto.UebernehmenCommand.ExecuteAsync(null);
        Assert.Equal("Bei «Haus Beispiel» fehlt der Name des neuen Kunden.", konto.Fehler);
        Assert.Empty(_t.Haupt.Dienste.Anlagen.Alle());
    }

    [Fact]
    public async Task Reisst_die_Verbindung_mittendrin_ab_ist_nichts_gespeichert_und_die_Auswahl_bleibt()
    {
        var konto = await Angemeldet(Anlage(1, "A"), Anlage(2, "B"));
        Deye.Vorher = (was, _) => was == "Wechselrichter 2" ? throw new CloudFehler("weg") : Task.CompletedTask;
        konto.AlleWaehlenCommand.Execute(null);

        await konto.UebernehmenCommand.ExecuteAsync(null);

        Assert.Equal("weg", konto.Fehler);
        Assert.True(konto.IstBereit);
        Assert.All(konto.Zeilen, z => Assert.True(z.Gewaehlt));
        Assert.Empty(_t.Haupt.Dienste.Anlagen.Alle());
        Assert.Empty(_t.Haupt.Dienste.Kunden.Alle());
    }

    [Fact]
    public async Task Verlaesst_man_die_Seite_wird_nichts_gespeichert()
    {
        var weiter = new TaskCompletionSource();
        var konto = await Angemeldet(Anlage(1));
        // Auch wenn die Antwort trotz Abbruch noch kommt.
        Deye.Vorher = (_, _) => weiter.Task;
        konto.Zeilen[0].Gewaehlt = true;
        var lauf = konto.UebernehmenCommand.ExecuteAsync(null);
        Assert.False(konto.IstBereit);

        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        weiter.SetResult();
        await lauf;

        Assert.Empty(_t.Haupt.Dienste.Anlagen.Alle());
        Assert.IsType<StartModell>(_t.Haupt.Inhalt);
    }

    [Fact]
    public async Task Gilt_die_Anmeldung_nicht_mehr_fehlt_nur_das_Passwort()
    {
        var konto = await Angemeldet(Anlage(1));
        Deye.Vorher = (_, _) => throw new CloudFehler("abgelaufen", neuAnmelden: true);
        await konto.AbrufenCommand.ExecuteAsync(null);

        Assert.True(konto.ZeigtAnmeldung);
        Assert.Equal("abgelaufen", konto.Fehler);
        Assert.Equal(("app", "geheim", "ich@example.com", ""), (konto.AppId, konto.AppSecret, konto.Benutzer, konto.Passwort));
        Assert.Null(_t.Haupt.Dienste.Cloud.Lies(Cloudanbieter.Deye)!.Sitzung);
    }

    [Fact]
    public async Task Abmelden_vergisst_den_Zugang_und_laesst_die_Kunden()
    {
        var konto = await Angemeldet(Anlage(1));
        konto.Zeilen[0].Gewaehlt = true;
        await konto.UebernehmenCommand.ExecuteAsync(null);

        Offen.AbmeldenCommand.Execute(null);
        Assert.True(Offen.IstAngemeldet);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Equal((false, "", "", false), (Offen.IstAngemeldet, Offen.AppId, Offen.AppSecret, Offen.HatZeilen));
        Assert.Null(_t.Haupt.Dienste.Cloud.Lies(Cloudanbieter.Deye));
        Assert.Single(_t.Haupt.Dienste.Kunden.Alle());
    }

    [Fact]
    public async Task Zugangsdaten_stehen_in_keiner_Datei_neben_der_Datenbank()
    {
        await Angemeldet(Anlage(1));
        foreach (var datei in Directory.GetFiles(_t.Ordner, "*", SearchOption.AllDirectories))
        {
            await using var strom = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var leser = new StreamReader(strom, Encoding.Latin1);
            var text = await leser.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("geheim", text);
            Assert.DoesNotContain("ich@example.com", text);
        }
    }

    [Fact]
    public void Der_Tresor_haelt_die_Anmeldung_ueber_einen_Neustart_ohne_Passwort()
    {
        var tresor = new Testtresor();
        var sitzung = new Cloudsitzung("token", new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero), Testcloud.Firma, 7);
        Assert.True(new Cloudablage(tresor).Merke(Cloudanbieter.Deye, new Cloudkontodaten("app", "geheim", "ich", sitzung)));

        var danach = new Cloudablage(tresor);
        Assert.Equal(new Cloudkontodaten("app", "geheim", "ich", sitzung), danach.Lies(Cloudanbieter.Deye));
        Assert.Null(danach.Lies(Cloudanbieter.Solarman));

        tresor.Passwort = "{kaputt";
        Assert.Null(new Cloudablage(tresor).Lies(Cloudanbieter.Deye));
        tresor.Defekt = true;
        Assert.False(new Cloudablage(tresor).Merke(Cloudanbieter.Deye, null));
    }

    [AvaloniaFact]
    public async Task Das_Fenster_zeigt_Auswahl_und_Werte()
    {
        _t.LegeKunde("Jemand");
        var fenster = _t.Zeige();
        var konto = await Angemeldet(Anlage(1));
        Testumgebung.Ruhe();
        Assert.Contains("Solar 678 W, Batterie 56 %", fenster.Texte());
        Assert.DoesNotContain("Kommt zu", fenster.Texte());

        konto.Zeilen[0].Gewaehlt = true;
        Testumgebung.Ruhe();
        Assert.Contains("Kommt zu", fenster.Texte());
        Assert.Contains(fenster.Sichtbar<TextBox>(), f => f.Text == "Familie Beispiel");
        Assert.True(fenster.Knopf("1 Anlage übernehmen").IsEffectivelyEnabled);
    }
}
