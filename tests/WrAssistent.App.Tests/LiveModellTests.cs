using System.Net;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Attrappe;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;

namespace WrAssistent.App.Tests;

public sealed class LiveModellTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    // 6.2 kW Solar, 2.1 kW in die Batterie, 1.2 kW Einspeisung, 2.9 kW im Haus.
    internal static Dictionary<ushort, ushort> Mittag()
    {
        var r = Beispiel.Lv15();
        r[500] = 2;
        r[588] = 62;
        r[590] = unchecked((ushort)-2100);
        (r[672], r[673]) = (3200, 3000);
        (r[625], r[690]) = (unchecked((ushort)-1200), 0xFFFF);
        r[653] = 2900;
        r[636] = 4100;
        return r;
    }

    private LiveModell Oeffne(DeyeAttrappe geraet, bool bekannt = true)
    {
        var anlage = _t.Oeffne(_t.Lege());
        var zugang = AuslesenModellTests.Zugang(modbus: geraet);
        if (bekannt)
        {
            _t.Speicher.MerkeVerbindung(anlage.Id, new Verbindungsangaben(IPAddress.Loopback));
        }

        return new LiveModell(_t.Haupt, anlage, zugang, TimeSpan.FromMilliseconds(50));
    }

    private static async Task Bis(Func<bool> erreicht)
    {
        for (var i = 0; i < 200 && !erreicht(); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.True(erreicht());
    }

    private static string N(string text) => text.Replace('\u00a0', ' ');

    [Fact]
    public async Task Zeigt_Leistung_und_Richtung()
    {
        await using var geraet = new DeyeAttrappe(false, Mittag());
        using var m = Oeffne(geraet);

        await Bis(() => m.HatWerte);

        Assert.Equal(("6.2 kW", "2.1 kW", "1.2 kW", "2.9 kW"), (N(m.Solar), N(m.Batterie), N(m.Netz), N(m.Haus)));
        Assert.Equal(("lädt", "Einspeisung"), (m.Batterierichtung, m.Netzrichtung));
        Assert.Equal(("4.1 kW", "27 % von 15 kW"), (N(m.Abgabe), N(m.Auslastung)));
        Assert.Equal(6, m.Zellen.Count(z => z)); // 27 % von 20 Zellen, angefangene zählen
        Assert.Equal("In Betrieb", m.Zustand);
    }

    [Fact]
    public async Task Aktualisiert_sich_und_erholt_sich_nach_einem_Ausfall()
    {
        await using var geraet = new DeyeAttrappe(false, Mittag());
        using var m = Oeffne(geraet);
        await Bis(() => m.HatWerte);

        geraet.Register[653] = 800;
        await Bis(() => N(m.Haus) == "800 W");

        geraet.Sende = _ => [null];
        await Bis(() => m.Unterbruch is not null);
        Assert.Equal("800 W", N(m.Haus)); // der letzte Stand bleibt, aber gekennzeichnet

        geraet.Sende = antwort => [antwort];
        await Bis(() => m.Unterbruch is null);
    }

    // Fehlende Werte dürfen nie als 0 erscheinen.
    [Fact]
    public async Task Nicht_gelesen_ist_nicht_null()
    {
        await using var geraet = new DeyeAttrappe(false, Mittag());
        geraet.Gesperrt.Add(672);
        using var m = Oeffne(geraet);

        await Bis(() => m.HatWerte);

        Assert.Equal("–", m.Solar);
    }

    [Fact]
    public async Task Ohne_Verbindung_fuehrt_es_zum_Auslesen()
    {
        await using var geraet = new DeyeAttrappe(false, Mittag());
        using var m = Oeffne(geraet, bekannt: false);

        Assert.True(m.BrauchtVerbindung);
        await m.Lauf;
        Assert.Empty(geraet.Anfragen);
    }

    [Fact]
    public async Task Verlassen_trennt()
    {
        await using var geraet = new DeyeAttrappe(false, Mittag());
        var m = Oeffne(geraet);
        await Bis(() => m.HatWerte);

        m.Dispose();
        await m.Lauf.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        var anfragen = geraet.Anfragen.Count;
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(anfragen, geraet.Anfragen.Count);
    }

    [Fact]
    public async Task Unbekanntes_Geraet_zeigt_nur_Hilfe()
    {
        await using var geraet = new DeyeAttrappe(false, new Dictionary<ushort, ushort> { [0] = 0x0ABC });
        using var m = Oeffne(geraet);

        await Bis(() => m.Hilfe is not null);

        Assert.False(m.HatWerte);
    }
}
