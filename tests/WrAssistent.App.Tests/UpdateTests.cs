using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Update;

namespace WrAssistent.App.Tests;

public sealed class UpdateTests : IDisposable
{
    private readonly Testupdates _updates = new();
    private readonly Testumgebung _t;
    private int _geschlossen;

    public UpdateTests()
    {
        _t = new Testumgebung(updates: _updates);
        _t.Haupt.Schliesse = () => _geschlossen++;
    }

    public void Dispose() => _t.Dispose();

    // Die Testversion hat den Bereich nicht. Das Modell selbst lässt sich trotzdem prüfen.
    private UpdateModell Oeffne()
    {
        if (!_t.HatUpdate)
        {
            return new UpdateModell(_t.Haupt, _updates);
        }

        _t.Haupt.OeffneBereich(BereichId.Update);
        return Assert.IsType<UpdateModell>(_t.Haupt.Inhalt);
    }

    [Fact]
    public void Nur_die_normale_App_kann_sich_aktualisieren() =>
        Assert.Equal(!Anwendung.KannSchreiben, _t.Haupt.Bereiche.Any(b => b.Id == BereichId.Update));

    [AvaloniaFact]
    public void Ohne_Klick_geht_die_App_nie_ins_Internet()
    {
        _t.Zeige();
        Oeffne();
        Testumgebung.Ruhe();
        Assert.Equal(0, _updates.Gesucht);
    }

    [Fact]
    public async Task Ist_die_neuste_Version_installiert_steht_das_da()
    {
        _updates.Antwort = () => Task.FromResult<Updateangebot?>(null);
        var m = Oeffne();
        Assert.False(m.KannInstallieren);

        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("Die App ist aktuell", m.Titel);
        Assert.False(m.KannInstallieren);
        Assert.True(m.KannSuchen);
    }

    [Fact]
    public async Task Eine_neue_Version_wird_genannt_und_nicht_von_selbst_installiert()
    {
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("Version 9.8.7 ist da", m.Titel);
        Assert.Contains("39 MB", m.Text);
        Assert.True(m.KannInstallieren);
        Assert.Equal(0, _updates.Gestartet);
    }

    [Fact]
    public async Task Kann_sich_die_App_nicht_ersetzen_wird_die_neue_Version_nur_genannt()
    {
        _updates.KannInstallieren = false;
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("Version 9.8.7 ist da", m.Titel);
        Assert.Contains("von Hand", m.Text);
        Assert.False(m.KannInstallieren);
        Assert.False(m.InstalliereCommand.CanExecute(null));
        Assert.False(m.LaedtUpdate);
        Assert.DoesNotContain("lädt", m.Uebertragung);
    }

    [Fact]
    public async Task Installieren_startet_das_Setup_und_schliesst_danach_die_App()
    {
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);
        await m.InstalliereCommand.ExecuteAsync(null);

        Assert.Equal((1, 1), (_updates.Gestartet, _geschlossen));
        Assert.Null(m.Fehler);
    }

    [Fact]
    public async Task Fehler_beim_Suchen_stehen_auf_der_Seite()
    {
        _updates.Antwort = () => Task.FromException<Updateangebot?>(new UpdateFehler("Keine Verbindung"));
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);

        Assert.Equal("Keine Verbindung", m.Fehler);
        Assert.True(m.KannSuchen);
        Assert.False(m.KannInstallieren);

        _updates.Antwort = () => Task.FromResult<Updateangebot?>(null);
        await m.SucheCommand.ExecuteAsync(null);
        Assert.Null(m.Fehler);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Scheitert_das_Installieren_bleibt_die_App_offen(bool beimLaden)
    {
        var fehler = new UpdateFehler("Prüfsumme falsch");
        _updates.Laden = (_, _) => beimLaden ? Task.FromException(fehler) : Task.CompletedTask;
        _updates.Startfehler = beimLaden ? null : fehler;
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);
        await m.InstalliereCommand.ExecuteAsync(null);

        Assert.Equal("Prüfsumme falsch", m.Fehler);
        Assert.Equal((0, 0), (_updates.Gestartet, _geschlossen));
        Assert.True(m.KannInstallieren);
        Assert.Equal(beimLaden ? 0 : 1, _updates.Freigegeben);
    }

    [Fact]
    public async Task Verlaesst_man_die_Seite_beim_Laden_wird_nichts_installiert()
    {
        var geladen = new TaskCompletionSource();
        var ende = CancellationToken.None;
        _updates.Laden = (_, e) =>
        {
            ende = e;
            return geladen.Task;
        };
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);
        var lauf = m.InstalliereCommand.ExecuteAsync(null);
        Assert.False(m.KannSuchen);
        Assert.False(m.KannInstallieren);

        m.Dispose();
        Assert.True(ende.IsCancellationRequested);
        // Auch wenn der Download im selben Augenblick fertig wird.
        geladen.SetResult();
        await lauf;

        Assert.Equal((0, 0), (_updates.Gestartet, _geschlossen));
        Assert.Equal(1, _updates.Freigegeben);
    }

    [Fact]
    public async Task Ein_laufendes_Backup_wird_zuerst_fertig()
    {
        using var weiter = new ManualResetEventSlim();
        _t.Haupt.Backup.Erstelle = (_, _) =>
        {
            weiter.Wait();
            return new WrAssistent.Daten.SicherungsErgebnis(true, null, 0, null);
        };
        _t.Haupt.Backup.SetzeZielordner(_t.Ordner);
        _t.Haupt.Backup.MerkePasswort("ein ganzer Satz");
        var m = Oeffne();
        await m.SucheCommand.ExecuteAsync(null);
        var backup = _t.Haupt.Backup.Sichere();

        var lauf = m.InstalliereCommand.ExecuteAsync(null);
        Assert.Equal(0, _updates.Gestartet);
        Assert.False(lauf.IsCompleted);

        weiter.Set();
        await backup;
        await lauf;
        Assert.Equal(1, _updates.Gestartet);
    }

    [AvaloniaFact]
    public async Task Das_Fenster_zeigt_die_Knoepfe_und_schliesst_sich_fuer_das_Setup()
    {
        if (!_t.HatUpdate)
        {
            return;
        }

        _t.Haupt.Schliesse = null;
        var fenster = _t.Zeige();
        var zu = false;
        fenster.Closed += (_, _) => zu = true;
        var m = Oeffne();
        Testumgebung.Ruhe();
        Assert.Contains($"Installiert ist Version {Anwendung.Version}.", fenster.Texte());

        await m.SucheCommand.ExecuteAsync(null);
        Testumgebung.Ruhe();
        Assert.NotNull(fenster.Knopf("Herunterladen und installieren"));

        await m.InstalliereCommand.ExecuteAsync(null);
        Assert.True(zu);
    }
}
