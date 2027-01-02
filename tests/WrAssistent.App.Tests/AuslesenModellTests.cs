using System.Net;
using System.Net.Sockets;
using Microsoft.Data.Sqlite;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Attrappe;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;
using WrAssistent.Verbindung;

namespace WrAssistent.App.Tests;

public sealed class AuslesenModellTests : IAsyncDisposable
{
    private static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    private readonly DeyeAttrappe _geraet = new(false, Beispiel.Lv15());
    private readonly Testumgebung _t;
    private AuslesenModell? _modell;

    public AuslesenModellTests() => _t = new Testumgebung(zugang: Zugang(modbus: _geraet));

    public async ValueTask DisposeAsync()
    {
        _modell?.Dispose();
        _t.Dispose();
        await _geraet.DisposeAsync();
    }

    // Sucht nur auf 127.0.0.1, wo das nachgebaute Gerät wartet.
    internal static Geraetezugang Zugang(DeyeAttrappe? solarman = null, DeyeAttrappe? modbus = null) => new(
        () => [new Netz(IPAddress.Parse("127.0.0.2"), 29)],
        new Suchports(FreierPort(), solarman?.Port ?? FreierPort(), modbus?.Port ?? FreierPort()),
        TimeSpan.FromMilliseconds(400));

    internal static int FreierPort()
    {
        using var horcher = new TcpListener(IPAddress.Loopback, 0);
        horcher.Start();
        return ((IPEndPoint)horcher.LocalEndpoint).Port;
    }

    private AuslesenModell Oeffne(Anlage anlage, Geraetezugang? zugang = null)
    {
        _t.Oeffne(anlage);
        return _modell = new AuslesenModell(_t.Haupt, _t.Haupt.Gewaehlt!, zugang ?? Zugang(modbus: _geraet));
    }

    [Fact]
    public async Task Suchen_verbindet_und_vergleicht_von_selbst()
    {
        _geraet.Register[109] = 100;
        var m = Oeffne(_t.Lege(Fuenfzehn with { ModellId = "lv-15" }));

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Null(m.Hilfe);
        Assert.Null(m.Taetigkeit);
        Assert.Equal("Deye 15 kW Niedervolt", m.Geraetename);
        Assert.Equal("127.0.0.1", m.IpText);
        Assert.Equal(15, m.Zeilen.Count);
        Assert.Equal(("Batt Capacity", "400 Ah", "400 Ah", Lesezustand.Stimmt), Kurz(m, "batterie.kapazitaet"));
        // Für 15 kW ist der Strom noch offen, darum kein Urteil.
        Assert.Equal(Lesezustand.KeinVergleich, Zeile(m, "batterie.entladestrom").Zustand);
        Assert.All(m.Zeilen, z => Assert.NotEqual("", z.Seite));
        Assert.Equal(m.Zeilen.Count, m.Zeilen.Select(z => (z.Seite, z.Feld)).Distinct().Count());
        Assert.Contains("Grid Set1: Grid Mode, Phase Type, Grid Level", m.VonHand);
        Assert.Empty(_t.Speicher.Istwerte(_t.Haupt.Gewaehlt!.Id));
    }

    [Fact]
    public async Task Abweichung_wird_gezeigt()
    {
        _geraet.Register[142] = 0;
        var m = Oeffne(_t.Lege(Fuenfzehn));

        await m.SucheCommand.ExecuteAsync(null);

        var zeile = Zeile(m, "arbeitsmodus");
        Assert.Equal((Lesezustand.Abweichung, "Selling First", "Zero Export To CT"),
            (zeile.Zustand, zeile.Gelesen, zeile.Soll));
    }

    // Der Vermerk «nur vorgesehen» gilt, bis jemand den Wert am Gerät sieht. Hier sieht ihn die App selbst.
    [Fact]
    public async Task Bestaetigt_das_Geraet_einen_vorgesehenen_Wert_gilt_er_als_abgelesen()
    {
        var anlage = _t.Lege(Fuenfzehn, art: Anlagenart.Bestand);
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "200";
        zeile.Uebernimm();
        Assert.Contains("batterie.ladestrom", _t.Haupt.Dienste.Vorgesehen.Werte(anlage.Id).Keys);
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;

        m.UebernehmenCommand.Execute(null);

        Assert.Empty(_t.Haupt.Dienste.Vorgesehen.Werte(anlage.Id));
        Assert.Equal("200", Pruefstand.Lies(_t.Haupt.Dienste, _t.Speicher.Alle().Single())!.Ist["batterie.ladestrom"]);
    }

    // Die Zeile ist nicht angewählt, das Gerät hat etwas anderes: Der Wert bleibt, was er war.
    [Fact]
    public async Task Weicht_das_Geraet_ab_bleibt_der_Wert_vorgesehen()
    {
        var anlage = _t.Lege(Fuenfzehn, art: Anlagenart.Bestand);
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "180";
        zeile.Uebernimm();
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;

        m.UebernehmenCommand.Execute(null);

        Assert.Contains("batterie.ladestrom", _t.Haupt.Dienste.Vorgesehen.Werte(anlage.Id).Keys);
    }

    [Fact]
    public async Task Uebernehmen_erst_nach_dem_Vergleich_am_Display()
    {
        var anlage = _t.Lege(Fuenfzehn);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "batterie.ladestrom", "180", _t.Haupt.Dienste.Jetzt,
            Herkunft.Abgetippt));
        (_geraet.Register[17], _geraet.Register[18]) = (0x1001, 0xC047);
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);

        Assert.False(m.UebernehmenCommand.CanExecute(null));
        Assert.Empty(_t.Haupt.Dienste.Firmware.Staende());
        m.Verglichen = true;
        // Was von Hand erfasst ist, bleibt, solange man die Zeile nicht selbst anwählt.
        Assert.False(Zeile(m, "batterie.ladestrom").Uebernehmen);
        Assert.Contains("180 A", Zeile(m, "batterie.ladestrom").Hinweis.Replace('\u00a0', ' '));
        m.UebernehmenCommand.Execute(null);

        var ist = _t.Speicher.Istwerte(anlage.Id).ToDictionary(i => i.SollwertId);
        Assert.Equal(("180", Herkunft.Abgetippt), (ist["batterie.ladestrom"].Wert, ist["batterie.ladestrom"].Herkunft));
        Assert.Equal(("400", Herkunft.Ausgelesen), (ist["batterie.kapazitaet"].Wert, ist["batterie.kapazitaet"].Herkunft));
        Assert.Equal("14 Werte übernommen.", m.Uebernommen);
        Assert.Equal("TEST000001", _t.Speicher.Alle().Single().Seriennummer);
        Assert.Equal("TEST000001", _t.Haupt.Dienste.Firmware.Staende()[anlage.Id].Seriennummer);
    }

    // Neue Anlagen beginnen ohne Vorauswahl. Ohne vollständige Eckdaten gibt es keinen Vergleich.
    [Fact]
    public async Task Unvollstaendige_Eckdaten_geben_keinen_Vergleich()
    {
        var m = Oeffne(_t.Lege(Auswahl.Leer));

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Empty(m.Zeilen);
        Assert.True(m.KannAnpassen);
        Assert.StartsWith("In den Eckdaten ist noch kein Modell gewählt.", m.Modellkonflikt);

        m.EckdatenAnpassenCommand.Execute(null);

        Assert.Empty(m.Zeilen);
        Assert.False(m.KannAnpassen);
        Assert.Contains("Batteriemodul, Anzahl Module", m.Modellkonflikt);
        Assert.Equal("lv-15", _t.Speicher.Alle().Single().Eckdaten.ModellId);
    }

    [Fact]
    public async Task Testbericht_landet_am_gewaehlten_Ort()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        await m.SucheCommand.ExecuteAsync(null);
        var ziel = Path.Combine(_t.Ordner, "bericht.txt");
        var dialoge = new Testdialoge { Text = ziel };
        _t.Haupt.Dialoge = dialoge;

        await m.SpeichereBerichtCommand.ExecuteAsync(null);
        Assert.Equal(m.Testbericht, File.ReadAllText(ziel));
        Assert.Contains("Gespeichert als «bericht.txt»", m.Berichtstand);

        dialoge.Text = Path.Combine(_t.Ordner, "fehlt", "bericht.txt");
        await m.SpeichereBerichtCommand.ExecuteAsync(null);
        Assert.StartsWith("Nicht gespeichert: ", m.Berichtstand);
    }

    // Das Gerät gehört vielleicht zu einer anderen Anlage. Dann darf nichts von ihm hier landen.
    [Fact]
    public async Task Vorhandene_Seriennummer_bleibt()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        (_t.Haupt.Gewaehlt!.Seriennummer, _t.Haupt.Gewaehlt.Firmware) = ("VON-HAND", "1.0");
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;

        Assert.Contains("TEST000001", m.Seriennummerwarnung);
        Assert.Contains("VON-HAND", m.Seriennummerwarnung);
        Assert.False(m.UebernehmenCommand.CanExecute(null));
        Assert.Equal("VON-HAND", _t.Haupt.Gewaehlt.Seriennummer);

        m.SeriennummerBerichtigenCommand.Execute(null);

        Assert.Null(m.Seriennummerwarnung);
        Assert.Equal(("TEST000001", "1.0"), Gespeichert());
        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);
        Assert.Equal(15, _t.Speicher.Istwerte(_t.Haupt.Gewaehlt.Id).Count);
    }

    // Was die App selbst eingetragen hat, hält sie aktuell. Von Hand Eingetragenes bleibt.
    [Theory]
    [InlineData("Protokoll 1.4, Haupt 2005-1100, Kommunikation 1001-C000", "Protokoll 1.5")]
    [InlineData("1.0", "1.0")]
    public async Task Nach_einem_Update_ersetzt_das_Auslesen_nur_die_eigene_Angabe(string vorher, string beginn)
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        _t.Haupt.Gewaehlt!.Firmware = vorher;
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;

        m.UebernehmenCommand.Execute(null);

        Assert.StartsWith(beginn, Gespeichert().Item2);
    }

    // Beim ersetzten Gerät stimmt auch die alte Firmware nicht mehr.
    [Fact]
    public async Task Ersetztes_Geraet_bringt_seine_Firmware_mit()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        (_t.Haupt.Gewaehlt!.Seriennummer, _t.Haupt.Gewaehlt.Firmware) = ("VON-HAND", "1.0");
        await m.SucheCommand.ExecuteAsync(null);

        m.GeraetErsetztCommand.Execute(null);

        Assert.Null(m.Seriennummerwarnung);
        Assert.Equal("TEST000001", Gespeichert().Item1);
        Assert.StartsWith("Protokoll 1.5", Gespeichert().Item2);
    }

    [Theory]
    [InlineData(" test000001 ")]
    [InlineData("")]
    public async Task Gleiche_oder_fehlende_Seriennummer_warnt_nicht(string nummer)
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        _t.Haupt.Gewaehlt!.Seriennummer = nummer;
        await m.SucheCommand.ExecuteAsync(null);

        Assert.Null(m.Seriennummerwarnung);
    }

    // Auch das Modell eines fremden Geräts gehört nicht in die Eckdaten.
    [Fact]
    public async Task Fremdes_Geraet_aendert_die_Eckdaten_nicht()
    {
        var m = Oeffne(_t.Lege());
        _t.Haupt.Gewaehlt!.Seriennummer = "ANDERE";
        await m.SucheCommand.ExecuteAsync(null);

        Assert.False(m.EckdatenAnpassenCommand.CanExecute(null));
        m.SeriennummerBerichtigenCommand.Execute(null);
        Assert.True(m.EckdatenAnpassenCommand.CanExecute(null));
    }

    // Widerspricht sich das Gerät, ist der gespeicherte gute Wert überholt.
    [Theory]
    [InlineData(170, 5, "nutzungszeiten.soc", "12", Lesezustand.Uneinheitlich, "Verschieden eingestellt: 12, 12, 12, 12, 5, 12")]
    [InlineData(142, 9, "arbeitsmodus", "Zero Export To CT", Lesezustand.NichtDeutbar, "Unbekannter Wert")]
    public async Task Unklarer_Wert_loescht_den_gespeicherten(int register, int roh, string id, string gespeichert,
        Lesezustand zustand, string hinweis)
    {
        _geraet.Register[(ushort)register] = (ushort)roh;
        var anlage = _t.Lege(Fuenfzehn);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, id, gespeichert, _t.Haupt.Dienste.Jetzt, Herkunft.Abgetippt));
        _t.Speicher.SpeichereEntscheidung(new Entscheidung(anlage.Id, id, Entscheid.Angenommen, ""));
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);

        var zeile = Zeile(m, id);
        Assert.Equal(zustand, zeile.Zustand);
        Assert.Contains(hinweis, zeile.Hinweis);
        Assert.Contains("Von Hand erfasst: ", zeile.Hinweis);
        Assert.Contains("Wird beim Übernehmen gelöscht", zeile.Hinweis);

        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);

        Assert.DoesNotContain(_t.Speicher.Istwerte(anlage.Id), i => i.SollwertId == id);
        Assert.Equal(Entscheid.Offen, _t.Speicher.Entscheidungen(anlage.Id).Single(e => e.SollwertId == id).Entscheid);
        Assert.StartsWith("14 Werte übernommen.", m.Uebernommen);
        Assert.Contains($"gilt als nicht geprüft: {zeile.Seite}, {zeile.Feld}", m.Uebernommen);
        Assert.DoesNotContain("Von Hand erfasst", Zeile(m, id).Hinweis);
        _t.Haupt.OeffneReiter(ReiterId.Pruefung);
        Assert.Contains(id, ((PruefungModell)_t.Haupt.Inhalt!).NichtGeprueft);
    }

    // Fehlt danach ein Wert oder weicht er ohne Begründung ab, ist die Einrichtung nicht mehr fertig.
    [Theory]
    [InlineData(170, 5, "nutzungszeiten.soc")]
    [InlineData(142, 9, "arbeitsmodus")]
    [InlineData(142, 0, "arbeitsmodus")]
    [InlineData(117, 15, "batterie.schwach")]
    public async Task Uebernehmen_oeffnet_den_bestaetigten_Schritt(int register, int roh, string id)
    {
        _geraet.Register[(ushort)register] = (ushort)roh;
        var anlage = _t.Lege(Fuenfzehn, erledigt: 99);
        var m = Oeffne(anlage);
        Assert.Equal("Fertig", _t.Haupt.Gewaehlt!.Fortschritt.Text);

        await Uebernimm(m);

        var offen = Assert.Single(_t.Speicher.Schritte(anlage.Id), s => s.Value != Schrittstand.Erledigt);
        Assert.Equal(Schrittstand.Offen, offen.Value);
        var schritt = _t.Haupt.Gewaehlt.Schritte.Single(s => s.Id == offen.Key);
        Assert.Contains(schritt.Felder, f => f.SollwertId == id);
        Assert.Contains($"In der Einrichtung wieder offen: {schritt.Nr} {schritt.Titel}.", m.Uebernommen);
        Assert.False(_t.Haupt.Gewaehlt.Fortschritt.Fertig);
        Assert.Equal("Einrichtung fortsetzen", _t.Haupt.Gewaehlt.WeiterText);
        Assert.Contains(new AbschlussModell(_t.Haupt, _t.Haupt.Gewaehlt).OffenePunkte,
            p => p.Text.Contains("Noch nicht eingestellt"));
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.Matches(@"^(\d+) von \d+ Schritten$", _t.Haupt.Anlagen.Single().Stand);
    }

    [Fact]
    public async Task Passende_Werte_lassen_die_Einrichtung_fertig()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn, erledigt: 99));

        await Uebernimm(m);

        Assert.Equal("15 Werte übernommen.", m.Uebernommen);
        Assert.Equal("Fertig", _t.Haupt.Gewaehlt!.Fortschritt.Text);
    }

    // Eine Begründung gilt nur für den Wert, zu dem sie geschrieben ist.
    [Theory]
    [InlineData("15", true)]
    [InlineData("14", false)]
    public async Task Begruendete_Abweichung_bleibt_erledigt(string begruendet, bool bleibt)
    {
        _geraet.Register[117] = 15;
        var anlage = _t.Lege(Fuenfzehn, erledigt: 99);
        _t.Haupt.Dienste.Entscheide.BestaetigeSchritt(anlage.Id, "batterie-schwach",
            Auswahl.Berechne(_t.Haupt.Dienste.Modul, Fuenfzehn).FuerEinrichtung(),
            [new Istwert(anlage.Id, "batterie.schwach", begruendet, _t.Haupt.Dienste.Jetzt, Herkunft.Abgetippt)],
            [new Entscheidung(anlage.Id, "batterie.schwach", Entscheid.Abgelehnt, "Wunsch des Kunden")]);
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);
        Zeile(m, "batterie.schwach").Uebernehmen = true;
        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);

        Assert.Equal(bleibt ? Schrittstand.Erledigt : Schrittstand.Offen,
            _t.Speicher.Schritte(anlage.Id)["batterie-schwach"]);
        Assert.Equal(bleibt ? "Wunsch des Kunden" : "", _t.Speicher.Entscheidungen(anlage.Id).Single().Begruendung);
    }

    // Umgekehrt fehlte ein Wert, und die Einrichtung hiesse trotzdem «Fertig».
    [Fact]
    public async Task Laesst_sich_der_Schritt_nicht_oeffnen_bleibt_der_Wert()
    {
        _geraet.Register[170] = 5;
        var anlage = _t.Lege(Fuenfzehn, erledigt: 99);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "nutzungszeiten.soc", "12", _t.Haupt.Dienste.Jetzt,
            Herkunft.Abgetippt));
        var m = Oeffne(anlage);
        Sql("CREATE TRIGGER zu BEFORE UPDATE ON schritte BEGIN SELECT RAISE(ABORT, 'gesperrt'); END");

        await Uebernimm(m);

        Assert.Equal("12", Assert.Single(_t.Speicher.Istwerte(anlage.Id)).Wert);
        Assert.Null(m.Uebernommen);
        Assert.Contains("gesperrt", _t.Haupt.Meldung);
    }

    // Was am Gerät steht, bestätigt die Eingabe. Wer sie gemacht hat, bleibt sichtbar.
    [Fact]
    public async Task Gleicher_Wert_bleibt_von_Hand_erfasst()
    {
        var anlage = _t.Lege(Fuenfzehn);
        var getippt = new Istwert(anlage.Id, "batterie.entladestrom", "210", _t.Haupt.Dienste.Jetzt, Herkunft.Abgetippt);
        _t.Speicher.SpeichereIstwert(getippt);
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);

        Assert.True(Zeile(m, "batterie.entladestrom").Uebernehmen);
        Assert.Equal("Von Hand erfasst, stimmt mit dem Gerät überein.", Zeile(m, "batterie.entladestrom").Hinweis);
        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);

        Assert.Equal(getippt, _t.Speicher.Istwerte(anlage.Id).Single(i => i.SollwertId == "batterie.entladestrom"));
        Assert.Equal(14, _t.Speicher.Istwerte(anlage.Id).Count(i => i.Herkunft == Herkunft.Ausgelesen));
        Assert.Equal("15 Werte übernommen.", m.Uebernommen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ohne_Speichern_bleibt_das_fremde_Geraet_gesperrt(bool ersetzt)
    {
        var anlage = _t.Lege(Fuenfzehn);
        _t.Speicher.Speichere(anlage with { Seriennummer = "ALT-1", Firmware = "1.0" });
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;
        var bestaetige = ersetzt ? m.GeraetErsetztCommand : m.SeriennummerBerichtigenCommand;
        Sql("ALTER TABLE anlagen RENAME TO weg");

        bestaetige.Execute(null);

        Assert.True(m.FalschesGeraet);
        Assert.False(m.UebernehmenCommand.CanExecute(null));
        Assert.Equal(("ALT-1", "1.0"), (_t.Haupt.Gewaehlt!.Seriennummer, _t.Haupt.Gewaehlt.Firmware));
        Assert.NotNull(_t.Haupt.Meldung);

        Sql("ALTER TABLE weg RENAME TO anlagen");
        bestaetige.Execute(null);
        Assert.False(m.FalschesGeraet);
        Assert.Equal("TEST000001", Gespeichert().Item1);
    }

    private static async Task Uebernimm(AuslesenModell m)
    {
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);
    }

    [Fact]
    public async Task Nicht_gelesen_behaelt_den_alten_Wert_und_sagt_es()
    {
        _geraet.Gesperrt.Add(340);
        var anlage = _t.Lege(Fuenfzehn);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "solar.max", "14500",
            new DateTimeOffset(2026, 3, 4, 12, 0, 0, TimeSpan.Zero), Herkunft.Ausgelesen));
        var m = Oeffne(anlage);
        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal(Lesezustand.NichtGelesen, Zeile(m, "solar.max").Zustand);
        Assert.Contains("Alter Wert vom 04.03.2026", Zeile(m, "solar.max").Hinweis);

        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);

        Assert.Equal("14500", _t.Speicher.Istwerte(anlage.Id).Single(i => i.SollwertId == "solar.max").Wert);
        Assert.Contains($"Nicht gelesen, der alte Wert bleibt: Work Mode1, Max Solar Power", m.Uebernommen);
    }

    // Der Haken gilt für die Werte, die beim Vergleichen angewählt waren.
    [Fact]
    public async Task Andere_Auswahl_verlangt_einen_neuen_Vergleich()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        await m.SucheCommand.ExecuteAsync(null);
        m.Verglichen = true;

        Zeile(m, "batterie.kapazitaet").Uebernehmen = false;

        Assert.False(m.Verglichen);
        Assert.False(m.UebernehmenCommand.CanExecute(null));
        m.Verglichen = true;
        m.UebernehmenCommand.Execute(null);
        Assert.Equal("14 Werte übernommen.", m.Uebernommen);
        Assert.False(Zeile(m, "batterie.kapazitaet").Uebernehmen);
    }

    [Fact]
    public async Task Fehler_der_Datenbank_beim_Auslesen_wird_gezeigt()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        Sql("ALTER TABLE istwerte RENAME TO weg");

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Null(m.Taetigkeit);
        Assert.Empty(m.Zeilen);
        Assert.StartsWith("Die gespeicherten Werte lassen sich nicht lesen: ", _t.Haupt.Meldung);
        Assert.NotNull(m.Testbericht);
    }

    [Theory]
    [InlineData("istwerte")]
    [InlineData("anlagen")]
    public async Task Fehler_der_Datenbank_beim_Anpassen_der_Eckdaten_wird_gezeigt(string tabelle)
    {
        var m = Oeffne(_t.Lege());
        await m.SucheCommand.ExecuteAsync(null);
        Sql($"ALTER TABLE {tabelle} RENAME TO weg");

        m.EckdatenAnpassenCommand.Execute(null);

        Assert.NotNull(_t.Haupt.Meldung);
        Assert.Contains(tabelle, _t.Haupt.Meldung);
    }

    private (string, string) Gespeichert() =>
        _t.Speicher.Alle().Single() is var a ? (a.Seriennummer, a.Firmware) : default;

    private void Sql(string text)
    {
        using var verbindung = new SqliteConnection($"Data Source={_t.Pfad};Pooling=False");
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = text;
        befehl.ExecuteNonQuery();
    }

    // Mit den Regeln eines anderen Modells darf nichts verglichen werden.
    [Fact]
    public async Task Anderes_Modell_in_den_Eckdaten_sperrt_den_Vergleich()
    {
        var m = Oeffne(_t.Lege());

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Empty(m.Zeilen);
        Assert.Contains("12 kW", m.Modellkonflikt!.Replace('\u00a0', ' '));
        Assert.False(m.UebernehmenCommand.CanExecute(null));

        m.EckdatenAnpassenCommand.Execute(null);

        Assert.Null(m.Modellkonflikt);
        Assert.Equal("lv-15", _t.Speicher.Alle().Single().Eckdaten.ModellId);
        Assert.Equal(15, m.Zeilen.Count);
    }

    [Fact]
    public async Task Nichts_gefunden_oeffnet_das_Formular()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn), Zugang());

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("Es wurde kein Logger gefunden.", m.Hilfe!.Meldung);
        Assert.True(m.FormularOffen);
        Angabe? gewuenscht = null;
        m.FeldGewuenscht += a => gewuenscht = a;
        m.Tipps.Single(t => t.HatFeld).Eingeben.Execute(null);
        Assert.Equal(Angabe.IpAdresse, gewuenscht);
    }

    [Fact]
    public async Task Fehlende_Seriennummer_laesst_sich_nachtragen()
    {
        await using var logger = new DeyeAttrappe(true, Beispiel.Lv15());
        var zugang = Zugang(solarman: logger);
        var anlage = _t.Lege(Fuenfzehn);
        var m = Oeffne(anlage, zugang);
        await m.SucheCommand.ExecuteAsync(null);
        Assert.Contains("Seriennummer", m.Hilfe!.Meldung);

        m.SerieText = "12x";
        await m.VerbindeCommand.ExecuteAsync(null);
        Assert.NotNull(m.SerieFehler);

        m.SerieText = $"{DeyeAttrappe.Serie}";
        m.FirmwareText = "DYDA_WiBLE_1.7";
        await m.VerbindeCommand.ExecuteAsync(null);

        Assert.Null(m.SerieFehler);
        Assert.Null(m.Hilfe);
        Assert.Equal(15, m.Zeilen.Count);
        Assert.Contains("DYDA_WiBLE_1.7", m.Testbericht);
        Assert.DoesNotContain("127.0.0.1", m.Testbericht);

        // Auch nach einem Neustart der App steht alles noch da.
        _t.StarteNeu();
        using var nochmals = new AuslesenModell(_t.Haupt, _t.Oeffne(anlage), Zugang());
        Assert.Equal(($"{DeyeAttrappe.Serie}", "DYDA_WiBLE_1.7", "127.0.0.1"),
            (nochmals.SerieText, nochmals.FirmwareText, nochmals.IpText));
    }

    // Wer Angaben eintippt und dann sucht, soll sie nicht nochmals eintippen müssen, auch wenn nichts antwortet.
    [Fact]
    public async Task Angaben_bleiben_auch_ohne_Fund()
    {
        var anlage = _t.Lege(Fuenfzehn);
        var m = Oeffne(anlage, Zugang());
        (m.IpText, m.SerieText, m.AdresseText, m.FirmwareText) = ("192.168.1.20", "4294967295", "7", "1.6");
        m.ArtWahl = m.Arten.Single(a => a.Id == "Solarman");
        m.ModellWahl = m.Modelle.Single(w => w.Id == "lv-15");

        await m.SucheCommand.ExecuteAsync(null);

        _t.StarteNeu();
        using var nochmals = new AuslesenModell(_t.Haupt, _t.Oeffne(anlage), Zugang());
        Assert.Equal(("192.168.1.20", "4294967295", "7", "1.6", "Solarman", "lv-15"),
            (nochmals.IpText, nochmals.SerieText, nochmals.AdresseText, nochmals.FirmwareText,
                nochmals.ArtWahl.Id, nochmals.ModellWahl.Id));
    }

    // Lassen sich die Angaben nicht speichern, soll das Auslesen trotzdem gehen.
    [Fact]
    public async Task Ohne_Ablage_wird_trotzdem_gelesen()
    {
        var anlage = _t.Lege(Fuenfzehn);
        var m = Oeffne(anlage);
        _t.Speicher.Loesche(anlage.Id);

        await m.SucheCommand.ExecuteAsync(null);

        Assert.StartsWith("Die Angaben zur Verbindung sind nicht gespeichert: ", _t.Haupt.Meldung);
        Assert.Equal(15, m.Zeilen.Count);
    }

    [Fact]
    public async Task Unbekanntes_Geraet_ohne_Werte_aber_mit_Testbericht()
    {
        _geraet.Register[0] = 0x0ABC;
        (_geraet.Register[20], _geraet.Register[21]) = (0, 0);
        var m = Oeffne(_t.Lege(Fuenfzehn));

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("Das Modell wurde nicht erkannt.", m.Hilfe!.Meldung);
        Assert.Empty(m.Zeilen);
        Assert.Contains("Modell: unbekannt", m.Testbericht);

        m.ModellWahl = m.Modelle.Single(w => w.Id == "lv-15");
        await m.VerbindeCommand.ExecuteAsync(null);

        Assert.Null(m.Hilfe);
        Assert.Equal(15, m.Zeilen.Count);
        Assert.Contains("von Hand gewählt", m.Geraetezusatz);
    }

    // Auch eine Wärmepumpe antwortet auf Port 502. Sie darf nie als Deye gelten, auch nicht mit Modell von Hand.
    [Fact]
    public async Task Aus_mehreren_Geraeten_waehlt_es_den_Deye()
    {
        await using var fremd = new DeyeAttrappe(false, new Dictionary<ushort, ushort> { [0] = 0x0ABC },
            IPAddress.Parse("127.0.0.3"), _geraet.Port);
        var m = Oeffne(_t.Lege(Fuenfzehn));
        m.ModellWahl = m.Modelle.Single(w => w.Id == "lv-15");

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("127.0.0.1", m.IpText);
        Assert.False(m.HatTreffer);
        Assert.Equal(15, m.Zeilen.Count);
    }

    [Fact]
    public async Task Bei_zwei_Wechselrichtern_waehlt_der_Installateur()
    {
        await using var zweiter = new DeyeAttrappe(false, Beispiel.Lv15(), IPAddress.Parse("127.0.0.3"), _geraet.Port);
        var m = Oeffne(_t.Lege(Fuenfzehn));

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Empty(m.Zeilen);
        Assert.Equal(2, m.Treffer.Count);
        await m.Treffer.Single(t => t.Zusatz.Contains("127.0.0.3")).Waehle.ExecuteAsync(null);
        Assert.Equal(("127.0.0.3", 15), (m.IpText, m.Zeilen.Count));
    }

    [Fact]
    public async Task Abbrechen_beendet_die_Suche()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        var suche = m.SucheCommand.ExecuteAsync(null);
        Assert.NotNull(m.Taetigkeit);
        Assert.False(m.SucheCommand.CanExecute(null));

        m.AbbrechenCommand.Execute(null);
        await suche;

        Assert.Null(m.Taetigkeit);
        Assert.Null(m.Hilfe);
        Assert.Empty(m.Zeilen);
    }

    [Fact]
    public async Task Verlassen_waehrend_der_Suche()
    {
        var m = Oeffne(_t.Lege(Fuenfzehn));
        var suche = m.SucheCommand.ExecuteAsync(null);

        m.Dispose();
        await suche;

        Assert.Empty(m.Zeilen);
    }

    private static Lesezeile Zeile(AuslesenModell m, string id) => m.Zeilen.Single(z => z.SollwertId == id);

    private static (string, string, string, Lesezustand) Kurz(AuslesenModell m, string id) =>
        Zeile(m, id) is var z ? (z.Feld, z.Gelesen.Replace('\u00a0', ' '), z.Soll.Replace('\u00a0', ' '), z.Zustand)
            : default;
}
