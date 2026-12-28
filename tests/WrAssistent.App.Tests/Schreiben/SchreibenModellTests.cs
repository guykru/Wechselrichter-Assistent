using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Schreiben;
using WrAssistent.Attrappe;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeSchreiben;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests.Schreiben;

// Der Reiter «Werte schreiben» gegen ein nachgebautes Gerät auf 127.0.0.1.
public sealed class SchreibenModellTests : IAsyncDisposable
{
    internal static readonly Eckdaten Fuenfzehn = new("lv-15", "lv-5", 4, 14500, 0.92m, false, false);

    private readonly DeyeAttrappe _geraet = new(false, Beispiel.Lv15());
    private readonly Testtresor _tresor = new();
    private readonly Testuhr _uhr = new();
    private readonly Testumgebung _t;
    private SchreibenModell? _modell;

    public SchreibenModellTests() => _t = new Testumgebung(uhr: _uhr, tresor: _tresor);

    public async ValueTask DisposeAsync()
    {
        _modell?.Dispose();
        _t.Dispose();
        await _geraet.DisposeAsync();
    }

    private Backupdienst Backup => _t.Haupt.Backup;

    private Guid Id => _t.Haupt.Gewaehlt!.Id;

    private IReadOnlyList<Aenderung> Buch => _t.Haupt.Dienste.Aenderungen.Alle(Id);

    private int Befehle => _geraet.Anfragen.Count(a => a[0] == 0x10);

    internal static void MerkeGeraet(Testumgebung t, Anlage anlage) =>
        t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(System.Net.IPAddress.Loopback));

    internal static Anlage Lege(Testumgebung t, Eckdaten? eckdaten = null, string batterie = "SE-G5.1 Pro-B")
    {
        var anlage = t.Lege(eckdaten ?? Fuenfzehn) with { Seriennummer = "TEST000001", Batterietyp = batterie };
        t.Speicher.Speichere(anlage);
        MerkeGeraet(t, anlage);
        return anlage;
    }

    // Die ausgelieferte Karte gibt die Ströme nicht frei. Ihr Ablauf bleibt für später geprüft.
    private static readonly Schreibkarte MitStroemen = Schreibkarte.Eingebettet with
    {
        Freigaben = [new("lv-15", null, Freigabestand.ImTest, [.. Schreibkarte.Eingebettet.Register.Select(e => e.Id)], "Test")],
    };

    private SchreibenModell Oeffne(Eckdaten? eckdaten = null, string batterie = "SE-G5.1 Pro-B", Schreibkarte? karte = null)
    {
        _t.Oeffne(Lege(_t, eckdaten, batterie));
        return _modell = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet),
            karte ?? Schreibkarte.Eingebettet);
    }

    private async Task<SchreibenModell> Lies(Eckdaten? eckdaten = null, string batterie = "SE-G5.1 Pro-B",
        Schreibkarte? karte = null)
    {
        var m = Oeffne(eckdaten, batterie, karte);
        await m.AuslesenCommand.ExecuteAsync(null);
        BeginneTest(_t, m);
        return m;
    }

    // Ohne begonnenen Schreibtest schreibt die Seite nichts. Geht es an diesem Gerät nicht, bleibt es dabei.
    internal static void BeginneTest(Testumgebung t, SchreibenModell m)
    {
        if (m.BeginneTestCommand.CanExecute(null))
        {
            m.BeginneTestCommand.Execute(null);
            t.Haupt.Rueckfrage!.Ja.Execute(null);
        }
    }

    private void RichteBackupEin()
    {
        _tresor.Passwort = SicherungAnsichtTests.Passwort;
        _t.Haupt.Dienste.Einstellungen.Setze(Sicherung.SchluesselZielordner,
            Directory.CreateDirectory(Path.Combine(_t.Ordner, "Stick")).FullName);
        Backup.Lade();
    }

    private static Schreibzeile Zeile(SchreibenModell m, string id) => m.Zeilen.Single(z => z.SollwertId == id);

    // Knopf in der Zeile, «Schreiben» in der Rückfrage, dann auf das Ende warten.
    private async Task Schreibe(SchreibenModell m, string id)
    {
        Zeile(m, id).Schreibe.Execute(null);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        await m.Lauf;
    }

    private static string Glatt(string? text) => (text ?? "").Replace('\u00a0', ' ');

    [Fact]
    public async Task Zeigt_jetzt_neu_und_Quelle()
    {
        _geraet.Register[117] = 15;
        _geraet.Register[166] = 20;
        var m = await Lies();

        Assert.Equal("Deye 15 kW Niedervolt", m.Geraetename);
        Assert.Null(m.GemeinsamerGrund);
        Assert.Equal(11, m.Zeilen.Count);
        var schwach = Zeile(m, "batterie.schwach");
        Assert.Equal(("15 %", "10 %", true), (Glatt(schwach.Jetzt), Glatt(schwach.Neu), schwach.KannSchreiben));
        Assert.Contains("Anleitung V8, S. 3", schwach.Quelle);
        Assert.Contains("Battery Setting", schwach.Ort);
        var kapazitaet = Zeile(m, "batterie.kapazitaet");
        Assert.True(kapazitaet.Stimmt);
        Assert.False(kapazitaet.KannSchreiben);
        Assert.Equal(0, Befehle);
    }

    [Fact]
    public async Task Ohne_Rueckfrage_kein_Befehl_und_Abbrechen_schreibt_nichts()
    {
        _geraet.Register[117] = 9;
        var m = await Lies();

        Zeile(m, "batterie.schwach").Schreibe.Execute(null);

        Assert.Equal("Low Batt von 9 % auf 10 % ändern?", Glatt(_t.Haupt.Rueckfrage!.Titel));
        Assert.Equal("Schreiben", _t.Haupt.Rueckfrage.JaText);
        _t.Haupt.Rueckfrage.Nein.Execute(null);
        await m.Lauf;
        Assert.Equal(0, Befehle);
        Assert.Empty(Buch);
    }

    [Fact]
    public async Task Eine_Freigabe_ein_Wert()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        _geraet.Register[145] = 0;
        var m = await Lies();

        await Schreibe(m, "batterie.schwach");

        Assert.Equal(1, Befehle);
        Assert.Equal((10, 0), ((int)_geraet.Register[117], (int)_geraet.Register[145]));
        Assert.True(m.ErgebnisIstGut);
        Assert.Contains("Geschrieben und zurückgelesen", m.Ergebnis);
        var a = Assert.Single(Buch);
        Assert.Equal((Schreibstand.Bestaetigt, RegelStatus.Bestaetigt), (a.Stand, a.WertStatus));
        Assert.Equal(9, _t.Haupt.Dienste.Aenderungen.Stand(a.GeraetestandId)!.Register[117]);
        var ist = _t.Speicher.Istwerte(Id).Single(i => i.SollwertId == "batterie.schwach");
        Assert.Equal(("10", Herkunft.Ausgelesen), (ist.Wert, ist.Herkunft));
        Assert.True(Zeile(m, "batterie.schwach").Stimmt);
        Assert.True(Zeile(m, "solarverkauf").KannSchreiben);
        Assert.False(Zeile(m, "solarverkauf").Schreibe.CanExecute(null)); // zuerst aufs Display schauen
        m.DisplayStimmtCommand.Execute(null);
        Assert.True(Zeile(m, "solarverkauf").Schreibe.CanExecute(null));
        Assert.NotNull(Backup.Stand.Zeit);
        Assert.Equal(a.Id, Assert.Single(Protokollablage.Einrichtung(_t.Haupt.Dienste, Id).Aenderungen).Id);
        Assert.Null(_t.Haupt.Rueckfrage);
    }

    [Fact]
    public async Task Doppelklick_schreibt_einmal()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var m = await Lies();
        Zeile(m, "batterie.schwach").Schreibe.Execute(null);
        var frage = _t.Haupt.Rueckfrage!;

        frage.Ja.Execute(null);
        frage.Ja.Execute(null);
        Assert.False(Zeile(m, "batterie.schwach").Schreibe.CanExecute(null));
        await m.Lauf;
        frage.Ja.Execute(null);
        await m.Lauf;

        Assert.Equal(1, Befehle);
        Assert.Single(Buch);
    }

    // Wer trotz Rückfrage weggeht, bricht den Befehl nicht ab. Das Ergebnis steht danach im Verlauf.
    [Fact]
    public async Task Verlassen_waehrend_des_Schreibens()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var m = await Lies();
        var gesendet = new TaskCompletionSource();
        using var weiter = new ManualResetEventSlim();
        _geraet.VorAntwort = _ =>
        {
            if (Befehle == 1)
            {
                gesendet.TrySetResult();
                weiter.Wait(TimeSpan.FromMilliseconds(300));
            }
        };
        Assert.Null(m.Ungespeichert);
        Zeile(m, "batterie.schwach").Schreibe.Execute(null);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        await gesendet.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.NotNull(m.Ungespeichert);
        m.Dispose();
        weiter.Set();
        await m.Lauf;

        Assert.Equal(Schreibstand.Bestaetigt, Assert.Single(Buch).Stand);
        Assert.Contains("Geschrieben und zurückgelesen", _t.Haupt.Meldung);
        Assert.Equal("10", _t.Speicher.Istwerte(Id).Single(i => i.SollwertId == "batterie.schwach").Wert);
    }

    // Wer während des Schreibens weggeht und zurückkommt, sieht, dass es noch läuft, und kann nichts dazwischen schieben.
    [Fact]
    public async Task Zurueck_waehrend_des_Schreibens()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var erste = await Lies();
        var gesendet = new TaskCompletionSource();
        using var weiter = new ManualResetEventSlim();
        _geraet.VorAntwort = _ =>
        {
            if (Befehle == 1)
            {
                gesendet.TrySetResult();
                weiter.Wait(TimeSpan.FromSeconds(3));
            }
        };
        Zeile(erste, "batterie.schwach").Schreibe.Execute(null);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        await gesendet.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        erste.Dispose();

        using var zweite = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet));

        Assert.True(zweite.Laeuft);
        Assert.False(zweite.AuslesenCommand.CanExecute(null));
        Assert.Null(zweite.Unterbrochen);
        Assert.Contains("Läuft noch", Assert.Single(zweite.Verlauf).Ergebnis);
        Assert.Contains("ändert gerade", _t.Haupt.Schliessgrund);

        weiter.Set();
        await erste.Lauf;

        Assert.False(zweite.Laeuft);
        Assert.True(zweite.AuslesenCommand.CanExecute(null));
        Assert.Null(zweite.Unterbrochen);
        Assert.Contains("Geschrieben", Assert.Single(zweite.Verlauf).Ergebnis);
        Assert.Null(_t.Haupt.Schliessgrund);
    }

    // Vor dem Senden bricht Weggehen die Änderung ab. Das muss der Installateur erfahren.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verlassen_vor_dem_Senden(bool mitBackup)
    {
        if (mitBackup)
        {
            RichteBackupEin();
        }

        _geraet.Register[117] = 9;
        var m = await Lies();
        string? warnung = null;
        m.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(m.Taetigkeit) && m.Taetigkeit?.Contains("Backup") == true)
            {
                warnung = m.Ungespeichert;
                m.Dispose();
            }
        };

        await Schreibe(m, "batterie.schwach");

        Assert.Contains("noch nicht gesendet", warnung);
        Assert.Null(_t.Haupt.Rueckfrage);
        Assert.Contains("Es wurde nichts geschrieben", _t.Haupt.Meldung);
        Assert.Equal(0, Befehle);
        Assert.Empty(Buch);
    }

    // Auch mit belegtem Batterietyp und eigenem Wert: Der freigegebene Schreibtest gilt ohne die Ströme.
    [Theory]
    [InlineData("batterie.ladestrom", "batterie.ladestrom")]
    [InlineData("batterie.entladestrom", "batterie.entladestrom")]
    [InlineData("netzladung.strom.betrieb", "netzladung.strom.inbetriebnahme")]
    public async Task Stroeme_sind_in_der_Testversion_gesperrt(string id, string eingabe)
    {
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, eingabe, "100", _uhr.GetUtcNow()));

        var zeile = Zeile(await Lies(), id);

        Assert.False(zeile.KannSchreiben);
        Assert.Contains("nicht freigegeben", zeile.Grund);
        Assert.Equal(0, Befehle);
    }

    [Fact]
    public async Task Offener_Strom_ohne_Eingabe()
    {
        var m = await Lies(karte: MitStroemen);

        var zeile = Zeile(m, "batterie.ladestrom");
        Assert.False(zeile.KannSchreiben);
        Assert.Contains("offen", zeile.Grund);
    }

    [Fact]
    public async Task Offener_Strom_mit_Eingabe()
    {
        RichteBackupEin();
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "batterie.ladestrom", "180", _uhr.GetUtcNow()));
        var m = await Lies(karte: MitStroemen);

        var zeile = Zeile(m, "batterie.ladestrom");
        Assert.Equal("180 A", Glatt(zeile.Neu));
        Assert.Contains("offen, vom Installateur", zeile.Quelle);
        zeile.Schreibe.Execute(null);
        Assert.Contains("höchstens 200 A: 4 × 50 A, SE-G5.1 Pro-B", Glatt(_t.Haupt.Rueckfrage!.Text));
        Assert.Contains("nicht aus den Regeln", _t.Haupt.Rueckfrage.Text);
        _t.Haupt.Rueckfrage.Ja.Execute(null);
        await m.Lauf;

        Assert.Equal(RegelStatus.Offen, Assert.Single(Buch).WertStatus);
        Assert.Equal(180, _geraet.Register[108]);
    }

    // Bei Niedervolt gibt es am Gerät nur ein Feld für den Netzladestrom. Eingegeben wird es im Schritt «Netzladung».
    [Fact]
    public async Task Netzladestrom_nimmt_die_Eingabe_aus_der_Einrichtung()
    {
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "netzladung.strom.inbetriebnahme", "100",
            _uhr.GetUtcNow()));

        var m = await Lies(karte: MitStroemen);

        Assert.Equal("100 A", Glatt(Zeile(m, "netzladung.strom.betrieb").Neu));
        Assert.True(Zeile(m, "netzladung.strom.betrieb").KannSchreiben);
    }

    [Fact]
    public async Task Unbekannte_Batterie_sperrt_nur_die_Stroeme()
    {
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "batterie.ladestrom", "180", _uhr.GetUtcNow()));
        _geraet.Register[117] = 9;
        var m = await Lies(batterie: "", karte: MitStroemen);

        Assert.False(Zeile(m, "batterie.ladestrom").KannSchreiben);
        Assert.Contains("Typenschild", Zeile(m, "batterie.ladestrom").Grund);
        Assert.True(Zeile(m, "batterie.schwach").KannSchreiben);
    }

    [Fact]
    public async Task Wochentage_nennen_Time_of_use()
    {
        _geraet.Register[146] = 0;
        var m = await Lies();

        Zeile(m, "wochentage").Schreibe.Execute(null);

        Assert.Contains("Time of use", _t.Haupt.Rueckfrage!.Text);
    }

    // Ändert sich nur ein Tag, steht genau das in der Rückfrage, und «Time of use» bleibt unerwähnt.
    [Fact]
    public async Task Wochentage_nennen_die_Tage()
    {
        _geraet.Register[146] = 0x3F;
        var m = await Lies();

        Zeile(m, "wochentage").Schreibe.Execute(null);

        Assert.Contains("von Time of use ein, Mo, Di, Mi, Do, Fr auf alle ein", _t.Haupt.Rueckfrage!.Titel);
        Assert.DoesNotContain("Schalter «Time of use»", _t.Haupt.Rueckfrage.Text);
    }

    // «Vorher sichern» heisst alles. Mit Lücken schreibt die App nicht.
    [Fact]
    public async Task Unvollstaendig_gelesen_sperrt()
    {
        _geraet.Register[117] = 9;
        _geraet.Gesperrt.Add(178);
        var m = await Lies();

        Assert.Contains("Register 178 bis 193", m.Unvollstaendig);
        Assert.False(Zeile(m, "batterie.schwach").Schreibe.CanExecute(null));

        _geraet.Gesperrt.Clear();
        await m.AuslesenCommand.ExecuteAsync(null);
        BeginneTest(_t, m);
        Assert.Null(m.Unvollstaendig);
        Assert.True(Zeile(m, "batterie.schwach").Schreibe.CanExecute(null));
    }

    // Beim Schreibtest vergleicht man Rohwerte. Sie stehen überall dort, wo die lesbaren Werte stehen.
    [Fact]
    public async Task Rohwerte_in_Rueckfrage_Ergebnis_und_Verlauf()
    {
        RichteBackupEin();
        _geraet.Register[146] = 0x13F;
        var m = await Lies();

        Zeile(m, "wochentage").Schreibe.Execute(null);
        Assert.Contains("Rohwert in Register 146: jetzt 319, neu 511.", _t.Haupt.Rueckfrage!.Text);
        _t.Haupt.Rueckfrage.Ja.Execute(null);
        await m.Lauf;

        Assert.Contains("Rohwert in Register 146: vorher 319, neu 511, gelesen 511.", m.Ergebnis);
        Assert.Contains("Rohwert in Register 146: vorher 319, neu 511, gelesen 511.", Assert.Single(m.Verlauf).Text);
    }

    // Nach einem Gerätetausch gehört der alte Wert zu einem anderen Gerät.
    [Fact]
    public async Task Kein_Zurueck_auf_ein_anderes_Geraet()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var m = await Lies();
        await Schreibe(m, "batterie.schwach");
        Assert.True(Assert.Single(m.Verlauf).KannZurueck);
        m.Dispose();
        _geraet.Register[7] = 0x3032;
        var anlage = _t.Speicher.Alle().Single(a => a.Id == Id) with { Seriennummer = "TEST000002" };
        _t.Speicher.Speichere(anlage);
        _t.Oeffne(anlage);
        m = _modell = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet));

        await m.AuslesenCommand.ExecuteAsync(null);

        Assert.Null(m.GemeinsamerGrund);
        Assert.False(Assert.Single(m.Verlauf).KannZurueck);
    }

    // Löschen nähme der laufenden Änderung den Eintrag im Änderungsbuch weg.
    [Fact]
    public void Waehrend_einer_Aenderung_loescht_die_App_keine_Anlage()
    {
        var anlage = Lege(_t);
        _t.Oeffne(anlage);
        _t.Haupt.Vorgang = new Vorgang("läuft");

        _t.Haupt.FrageLoeschen(_t.Haupt.Gewaehlt!);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Contains("läuft noch", _t.Haupt.Meldung);
        Assert.Contains(_t.Speicher.Alle(), a => a.Id == anlage.Id);
        _t.Haupt.Vorgang = null;
    }

    [Fact]
    public async Task Fremde_Seriennummer_sperrt_alles_mit_einem_Grund()
    {
        _geraet.Register[7] = 0x3032;
        _geraet.Register[117] = 9;
        var m = await Lies();

        Assert.Contains("Seriennummer", m.GemeinsamerGrund);
        Assert.All(m.Zeilen, z => Assert.False(z.KannSchreiben));
    }

    [Fact]
    public async Task Ungewiss_sperrt_bis_zum_Auslesen()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        _geraet.Register[145] = 0;
        var m = await Lies();
        _geraet.Sende = antwort => Befehle > 0 ? [] : [antwort];

        await Schreibe(m, "batterie.schwach");

        Assert.False(m.ErgebnisIstGut);
        Assert.Contains("Ergebnis unbekannt", m.Ergebnis);
        Assert.True(m.MussNeuAuslesen);
        Assert.False(Zeile(m, "solarverkauf").Schreibe.CanExecute(null));
        Assert.Equal(Schreibstand.Ungewiss, Assert.Single(Buch).Stand);
        Assert.DoesNotContain(_t.Speicher.Istwerte(Id), i => i.SollwertId == "batterie.schwach");

        _geraet.Sende = antwort => [antwort];
        await m.AuslesenCommand.ExecuteAsync(null);
        Assert.False(Zeile(m, "solarverkauf").Schreibe.CanExecute(null));
        m.DisplayStimmtCommand.Execute(null);

        Assert.False(m.MussNeuAuslesen);
        Assert.True(Zeile(m, "solarverkauf").Schreibe.CanExecute(null));
        Assert.Equal(1, Befehle);
    }

    // Was am Gerät gilt, ist nicht mehr der gespeicherte Wert.
    [Fact]
    public async Task Ungewiss_loescht_den_alten_Istwert()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var m = await Lies();
        _t.Speicher.SpeichereIstwert(new Istwert(Id, "batterie.schwach", "9", _uhr.GetUtcNow(), Herkunft.Ausgelesen));
        _geraet.Sende = antwort => Befehle > 0 ? [] : [antwort];

        await Schreibe(m, "batterie.schwach");

        Assert.DoesNotContain(_t.Speicher.Istwerte(Id), i => i.SollwertId == "batterie.schwach");
    }

    [Fact]
    public async Task Nicht_uebernommen_sperrt_und_nennt_den_gelesenen_Wert()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        _geraet.Ignoriert.Add(117);
        var m = await Lies();

        await Schreibe(m, "batterie.schwach");

        Assert.False(m.ErgebnisIstGut);
        Assert.Contains("9 %", Glatt(m.Ergebnis));
        Assert.Contains("am Display prüfen", m.Ergebnis);
        Assert.True(m.MussNeuAuslesen);
        Assert.Equal("9 %", Glatt(Assert.Single(Buch).GelesenText));
    }

    [Fact]
    public async Task Inzwischen_geaendert_schreibt_nicht()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var m = await Lies();
        _geraet.Register[117] = 8;

        await Schreibe(m, "batterie.schwach");

        Assert.Equal(0, Befehle);
        Assert.Empty(Buch);
        Assert.Contains("nichts geschrieben", m.Ergebnis);
        Assert.True(m.MussNeuAuslesen);
    }

    [Fact]
    public async Task Backup_scheitert_fragt_nach()
    {
        _geraet.Register[117] = 9;
        _geraet.Register[145] = 0;
        var m = await Lies();

        await Schreibe(m, "batterie.schwach");

        Assert.Equal(0, Befehle);
        Assert.Equal("Ohne Backup schreiben?", _t.Haupt.Rueckfrage!.Titel);
        _t.Haupt.Rueckfrage.Nein.Execute(null);
        await m.Lauf;
        Assert.Equal(0, Befehle);

        await Schreibe(m, "batterie.schwach");
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        await m.Lauf;
        Assert.Equal(1, Befehle);

        m.DisplayStimmtCommand.Execute(null);

        // Einmal entschieden gilt es, solange die Seite offen ist.
        await Schreibe(m, "solarverkauf");
        Assert.Null(_t.Haupt.Rueckfrage);
        Assert.Equal(2, Befehle);
    }

    [Fact]
    public async Task Alter_Wert_zurueck()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var m = await Lies();
        await Schreibe(m, "batterie.schwach");

        m.DisplayStimmtCommand.Execute(null);

        var erste = Assert.Single(m.Verlauf);
        Assert.True(erste.KannZurueck);
        erste.Zurueck!.Execute(null);
        Assert.Equal("Low Batt von 10 % auf 9 % ändern?", Glatt(_t.Haupt.Rueckfrage!.Titel));
        _t.Haupt.Rueckfrage.Ja.Execute(null);
        await m.Lauf;

        Assert.Equal(9, _geraet.Register[117]);
        Assert.Equal(2, Buch.Count);
        Assert.Equal(Buch[1].Id, Buch[0].MachtRueckgaengig);
        Assert.Equal("9", _t.Speicher.Istwerte(Id).Single(i => i.SollwertId == "batterie.schwach").Wert);
        Assert.Contains("zurückgeschrieben", m.Verlauf[0].Titel);
    }

    [Fact]
    public void Unterbrochene_Aenderung_wird_gezeigt()
    {
        var anlage = Lege(_t);
        var stand = new Geraetestand(Guid.NewGuid(), anlage.Id, _uhr.GetUtcNow(), "lv-15", "TEST000001", "",
            new Dictionary<ushort, ushort> { [117] = 9 });
        _t.Haupt.Dienste.Aenderungen.Beginne(stand, new Aenderung(Guid.NewGuid(), anlage.Id, stand.Id, "batterie.schwach",
            "Batt Set3, Low Batt", RegelStatus.Bestaetigt, 117, [9], [10], null, "9 %", "10 %", "", Schreibstand.Begonnen, "",
            _uhr.GetUtcNow(), null, null));
        _t.Oeffne(anlage);

        _modell = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet));

        Assert.Contains("Ergebnis unbekannt", Assert.Single(_modell.Verlauf).Ergebnis);
        Assert.False(_modell.Verlauf[0].KannZurueck);
        Assert.Contains("unterbrochen", _modell.Unterbrochen);
    }

    // Eine spätere bestätigte Änderung derselben Einstellung klärt, was gilt.
    [Fact]
    public async Task Unterbrochene_Aenderung_ist_nach_einer_bestaetigten_erledigt()
    {
        RichteBackupEin();
        _geraet.Register[117] = 9;
        var anlage = Lege(_t);
        var stand = new Geraetestand(Guid.NewGuid(), anlage.Id, _uhr.GetUtcNow(), "lv-15", "TEST000001", "",
            new Dictionary<ushort, ushort> { [117] = 9 });
        _t.Haupt.Dienste.Aenderungen.Beginne(stand, new Aenderung(Guid.NewGuid(), anlage.Id, stand.Id, "batterie.schwach",
            "Batt Set3, Low Batt", RegelStatus.Bestaetigt, 117, [9], [10], null, "9 %", "10 %", "", Schreibstand.Begonnen, "",
            _uhr.GetUtcNow().AddMinutes(-5), null, null));
        _t.Oeffne(anlage);
        var m = _modell = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet));
        await m.AuslesenCommand.ExecuteAsync(null);
        Assert.NotNull(m.Unterbrochen);
        BeginneTest(_t, m);

        await Schreibe(m, "batterie.schwach");

        Assert.True(m.ErgebnisIstGut);
        Assert.Null(m.Unterbrochen);
    }

    [Theory]
    [InlineData(Schreibstand.Bestaetigt, "alter Wert zurückgeschrieben")]
    [InlineData(Schreibstand.Abgelehnt, "alten Wert zurückschreiben")]
    [InlineData(Schreibstand.Ungewiss, "alten Wert zurückschreiben")]
    public void Zurueckgeschrieben_heisst_es_nur_wenn_es_gelang(Schreibstand stand, string text)
    {
        var a = new Aenderung(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "batterie.schwach", "Low Batt",
            RegelStatus.Bestaetigt, 117, [10], [9], null, "10 %", "9 %", "", stand, "", _uhr.GetUtcNow(), null, Guid.NewGuid());

        Assert.Equal($"Low Batt, {text}", Aenderungszeile.Aus(a, null).Titel);
    }

    [Fact]
    public async Task Nicht_erreichbar()
    {
        _t.Oeffne(Lege(_t));
        var m = _modell = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang());

        await m.AuslesenCommand.ExecuteAsync(null);

        Assert.NotNull(m.Hilfe);
        Assert.Empty(m.Zeilen);
        Assert.False(m.Laeuft);
    }

    [Fact]
    public void Ohne_Verbindungsangaben_zuerst_auslesen()
    {
        _t.Oeffne(_t.Lege(Fuenfzehn));

        _modell = new SchreibenModell(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet));

        Assert.True(_modell.BrauchtVerbindung);
        Assert.False(_modell.AuslesenCommand.CanExecute(null));
    }

    // Der Reiter steht nur dort, wo es Sollwerte gibt.
    [Fact]
    public void Reiter_ist_angemeldet()
    {
        var bekannt = _t.Oeffne(_t.Lege(Fuenfzehn));
        Assert.Contains(_t.Haupt.Reiter, r => r.Name == "Werte schreiben");
        Assert.NotNull(bekannt);
        _t.Oeffne(_t.Lege(Fuenfzehn with { ModellId = "anderes" }));
        Assert.DoesNotContain(_t.Haupt.Reiter, r => r.Name == "Werte schreiben");
    }
}
