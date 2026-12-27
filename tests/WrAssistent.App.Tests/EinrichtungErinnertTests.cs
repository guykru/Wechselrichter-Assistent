using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

// «Später, und daran erinnern» in der Einrichtung. Die Testuhr steht auf dem 15.06.2026.
public sealed class EinrichtungErinnertTests : IDisposable
{
    private readonly Testumgebung _t = new(uhr: new Testuhr());

    public void Dispose() => _t.Dispose();

    private ErinnerungSpeicher Speicher => _t.Haupt.Dienste.Erinnerungen;

    private EinrichtungModell Einrichtung(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Einrichtung);
        return Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
    }

    [Fact]
    public void Erinnern_stellt_den_Schritt_zurueck_und_merkt_ihn_fuer_morgen()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var m = Einrichtung(anlage);
        var titel = m.Aktuell.Titel;
        Assert.True(m.KannErinnern);

        m.ErinnereCommand.Execute(null);

        var erinnerung = Assert.Single(Speicher.Offene());
        Assert.Equal((kunde.Id, new DateOnly(2026, 6, 16), $"Haus Beispiel: {titel}"),
            (erinnerung.KundeId, erinnerung.Faellig, erinnerung.Text));
        Assert.Equal(Schrittstand.Spaeter, _t.Speicher.Schritte(anlage.Id)["sperre"]);
        Assert.Equal("batterie", m.Aktuell.Id);
    }

    [Fact]
    public void Ohne_Kunde_gibt_es_nichts_zu_erinnern()
    {
        var m = Einrichtung(_t.Lege());
        Assert.False(m.KannErinnern);

        m.ErinnereCommand.Execute(null);

        Assert.Empty(Speicher.Offene());
        Assert.Equal("sperre", m.Aktuell.Id);
    }

    [Fact]
    public void Ein_Schritt_wird_nur_einmal_gemerkt()
    {
        var anlage = _t.Lege(kunde: _t.LegeKunde());
        var m = Einrichtung(anlage);
        m.ErinnereCommand.Execute(null);

        m.Oeffne("sperre");

        Assert.False(m.KannErinnern);
        Assert.True(m.IstGemerkt);
        m.ErinnereCommand.Execute(null);
        Assert.Single(Speicher.Offene());
    }

    [Fact]
    public void Bestaetigen_erledigt_die_Erinnerung_zu_diesem_Schritt()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var m = Einrichtung(anlage);
        m.ErinnereCommand.Execute(null);
        Speicher.Merke(kunde.Id, new DateOnly(2026, 7, 1), "Etwas anderes");
        m.Oeffne("sperre");

        m.Bestaetige();

        Assert.Equal("Etwas anderes", Assert.Single(Speicher.Offene()).Text);
        Assert.Equal(_t.Haupt.Dienste.Jetzt,
            Speicher.Kunde(kunde.Id).Single(e => e.Text.StartsWith("Haus Beispiel", StringComparison.Ordinal)).Erledigt);
    }

    [Fact]
    public void Ein_erledigter_Schritt_braucht_keine_Erinnerung()
    {
        var anlage = _t.Lege(kunde: _t.LegeKunde(), erledigt: 3);
        var m = Einrichtung(anlage);

        m.Oeffne("sperre");

        Assert.False(m.KannErinnern);
        Assert.False(m.IstGemerkt);
    }

    [AvaloniaFact]
    public void Der_Knopf_steht_nur_bei_Anlagen_mit_Kunde()
    {
        Einrichtung(_t.Lege(kunde: _t.LegeKunde()));
        var fenster = _t.Zeige();
        Assert.True(fenster.Finde<Button>("Erinnern").IsEffectivelyVisible);

        Einrichtung(_t.Lege(name: "Ohne Kunde"));
        Testumgebung.Ruhe();

        Assert.DoesNotContain(fenster.Sichtbar<Button>(), k => k.Name == "Erinnern");
    }
}
