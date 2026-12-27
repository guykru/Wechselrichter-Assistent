using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Schreiben;
using WrAssistent.Attrappe;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen.Tests;

namespace WrAssistent.App.Tests.Schreiben;

// Der geführte Schreibtest gegen ein nachgebautes Gerät auf 127.0.0.1.
public sealed class SchreibtestTests : IAsyncDisposable
{
    private readonly DeyeAttrappe _geraet = new(false, Beispiel.Lv15());
    private readonly Testdialoge _dialoge = new();
    private readonly Testumgebung _t;
    private SchreibenModell _m;

    public SchreibtestTests()
    {
        var tresor = new Testtresor { Passwort = SicherungAnsichtTests.Passwort };
        _t = new Testumgebung(uhr: new Testuhr(), tresor: tresor);
        _t.Haupt.Dialoge = _dialoge;
        _t.Haupt.Dienste.Einstellungen.Setze(Sicherung.SchluesselZielordner,
            Directory.CreateDirectory(Path.Combine(_t.Ordner, "Stick")).FullName);
        _t.Haupt.Backup.Lade();
        _t.Oeffne(SchreibenModellTests.Lege(_t));
        _m = Neu();
    }

    private int Befehle => _geraet.Anfragen.Count(a => a[0] == 0x10);

    public async ValueTask DisposeAsync()
    {
        _m.Dispose();
        _t.Dispose();
        await _geraet.DisposeAsync();
    }

    private SchreibenModell Neu() => new(_t.Haupt, _t.Haupt.Gewaehlt!, AuslesenModellTests.Zugang(modbus: _geraet));

    private Task Lies() => _m.AuslesenCommand.ExecuteAsync(null);

    private void Ja() => _t.Haupt.Rueckfrage!.Ja.Execute(null);

    private Schreibzeile Zeile(string id) => _m.Zeilen.Single(z => z.SollwertId == id);

    private async Task Schreibe(string id)
    {
        Zeile(id).Schreibe.Execute(null);
        Ja();
        await _m.Lauf;
    }

    private async Task Zurueck()
    {
        _m.Verlauf[0].Zurueck!.Execute(null);
        Ja();
        await _m.Lauf;
    }

    private static string Glatt(string? text) => (text ?? "").Replace('\u00a0', ' ');

    [Fact]
    public async Task Ohne_begonnenen_Test_geht_nichts()
    {
        _geraet.Register[340] = 14000;
        await Lies();

        Assert.True(_m.TestFehlt);
        Assert.False(Zeile("solar.max").Schreibe.CanExecute(null));

        SchreibenModellTests.BeginneTest(_t, _m);

        Assert.True(_m.TestLaeuft);
        Assert.False(_m.TestFehlt);
        Assert.True(Zeile("solar.max").Schreibe.CanExecute(null));
        Assert.Equal(0, Befehle);
    }

    // Der ganze Weg für eine Einstellung: verstellen, schreiben, ansehen, zurück, ansehen, zurückstellen, vergleichen.
    [Fact]
    public async Task Eine_Einstellung_von_Anfang_bis_Ende()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        Assert.Contains("einen leicht anderen Wert", _m.Testschritt);

        _geraet.Register[340] = 14000;
        await Lies();
        Assert.Contains("Schreibe 14500 W", Glatt(_m.Testschritt));
        await Schreibe("solar.max");
        Assert.Contains("14500 W?", Glatt(_m.Displayfrage));
        Assert.Null(_m.Testschritt);
        Assert.False(_m.VergleicheCommand.CanExecute(null));
        Assert.False(_m.Verlauf[0].Zurueck!.CanExecute(null));

        _m.DisplayStimmtCommand.Execute(null);
        Assert.Contains("alten Wert zurück", _m.Testschritt);
        Assert.Contains("noch zurückzuschreiben", Zeile("solar.max").Teststand);
        await Zurueck();
        _m.DisplayStimmtCommand.Execute(null);

        Assert.Equal("Schreibtest bestanden", Zeile("solar.max").Teststand);
        Assert.StartsWith("1 von 11", _m.Teststand);
        Assert.Contains("wieder 14500 W ein", Glatt(_m.Testschritt));
        await _m.VergleicheCommand.ExecuteAsync(null);
        Assert.False(_m.VergleichIstGut);
        Assert.Contains("(Register 340): am Anfang 14500, jetzt 14000", _m.Vergleich);

        _geraet.Register[340] = 14500;
        await _m.VergleicheCommand.ExecuteAsync(null);
        Assert.True(_m.VergleichIstGut);
        Assert.DoesNotContain("Max Solar", _m.Testschritt);
        Assert.Equal(2, Befehle);
    }

    // Die Reihenfolge ist ein Vorschlag. Was begonnen ist, kommt zuerst zu Ende.
    [Fact]
    public async Task Begonnenes_zuerst_fertig()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        _geraet.Register[117] = 9;
        await Lies();
        await Schreibe("batterie.schwach");

        _m.DisplayStimmtCommand.Execute(null);

        Assert.Contains("Low Batt: Schreibe unter «Bisherige Änderungen» den alten Wert zurück", _m.Testschritt);
    }

    [Fact]
    public async Task Vergleich_findet_eine_Nebenwirkung()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        _geraet.Register[180] = 7;

        await _m.VergleicheCommand.ExecuteAsync(null);

        Assert.Contains("Register 180: am Anfang 0, jetzt 7", _m.Vergleich);
    }

    // Der Stopp gilt auch nach einem Neustart und nach neuem Auslesen.
    [Fact]
    public async Task Display_zeigt_etwas_anderes_stoppt_alles()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        _geraet.Register[340] = 14000;
        _geraet.Register[117] = 9;
        await Lies();
        await Schreibe("solar.max");

        _m.DisplayStimmtNichtCommand.Execute(null);
        Assert.Null(_m.Teststopp);
        Ja();

        Assert.Contains("14500 W", Glatt(_m.Teststopp));
        Assert.Null(_m.Displayfrage);
        _m.Dispose();
        _m = Neu();
        await Lies();
        Assert.NotNull(_m.Teststopp);
        Assert.False(Zeile("batterie.schwach").Schreibe.CanExecute(null));
        Assert.False(_m.Verlauf[0].Zurueck!.CanExecute(null));
        Assert.Equal(1, Befehle);

        SchreibenModellTests.BeginneTest(_t, _m);
        Assert.Null(_m.Teststopp);
        Assert.True(Zeile("batterie.schwach").Schreibe.CanExecute(null));
    }

    [Fact]
    public async Task Die_offene_Frage_ueberlebt_einen_Neustart()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        _geraet.Register[340] = 14000;
        await Lies();
        await Schreibe("solar.max");
        _m.Dispose();

        _m = Neu();

        Assert.NotNull(_m.Displayfrage);
        await Lies();
        Assert.NotNull(_m.Displayfrage);
        Assert.False(Zeile("solar.max").Schreibe.CanExecute(null));
    }

    // Der Anfang gehört zu einem anderen Gerät.
    [Fact]
    public async Task Nach_einem_Geraetetausch_braucht_es_einen_neuen_Test()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        _m.Dispose();
        _geraet.Register[7] = 0x3032;
        _geraet.Register[117] = 9;
        var anlage = _t.Speicher.Alle().Single() with { Seriennummer = "TEST000002" };
        _t.Speicher.Speichere(anlage);
        _t.Oeffne(anlage);
        _m = Neu();

        await Lies();

        Assert.False(_m.TestLaeuft);
        Assert.True(_m.TestFehlt);
        Assert.False(Zeile("batterie.schwach").Schreibe.CanExecute(null));
    }

    [Fact]
    public async Task Testblatt_ohne_Seriennummer_mit_Rohwerten()
    {
        await Lies();
        SchreibenModellTests.BeginneTest(_t, _m);
        _geraet.Register[340] = 14000;
        await Lies();
        await Schreibe("solar.max");
        _m.DisplayStimmtCommand.Execute(null);
        await Zurueck();
        _m.DisplayStimmtCommand.Execute(null);
        _dialoge.Text = Path.Combine(_t.Ordner, "blatt.txt");

        await _m.SpeichereTestblattCommand.ExecuteAsync(null);

        var text = await File.ReadAllTextAsync(_dialoge.Text, TestContext.Current.CancellationToken);
        Assert.Contains("solar.max: bestanden", text);
        Assert.Contains("batterie.schwach: nicht geprüft", text);
        Assert.Contains("Protokollversion: 1.5", text);
        Assert.Contains("vorher 14000, neu 14500, gelesen 14500. Display stimmt.", text);
        Assert.Contains("\n141 = 1\n", text);
        Assert.DoesNotContain("TEST000001", text);
        Assert.DoesNotContain("127.0.0.1", text);
        Assert.DoesNotContain("\n3 = ", text);
        Assert.Contains("blatt.txt", _m.Blattstand);
    }
}
