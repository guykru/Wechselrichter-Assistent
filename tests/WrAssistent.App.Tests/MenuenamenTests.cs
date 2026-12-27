using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

// Der Installateur bestätigt am Display, dass Menü und Felder so heissen wie in der App. Das gilt je Modell
// und Schritt. Die Testuhr steht auf dem 15.06.2026.
public sealed class MenuenamenTests : IDisposable
{
    private static readonly Eckdaten Fuenfzehn = Testumgebung.Zwoelf with { ModellId = "lv-15" };

    private readonly Testumgebung _t = new(uhr: new Testuhr());

    public void Dispose() => _t.Dispose();

    private Menuenamen Namen => new(_t.Haupt.Dienste.Einstellungen);

    private static IReadOnlyList<Schritt> Schritte(Eckdaten? e = null) => new DeyeModul().Schritte(e ?? Testumgebung.Zwoelf);

    private EinrichtungModell Einrichtung(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Einrichtung);
        return Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
    }

    // ---- Speicher ----

    [Fact]
    public void Ohne_Bestaetigung_bleiben_die_Schritte_wie_in_den_Regeln()
    {
        var schritte = Schritte();

        Assert.Equal(schritte, Namen.Wende("lv-12", schritte));
        Assert.Contains(schritte, s => s.MenueStatus == RegelStatus.Offen);
    }

    [Fact]
    public void Bestaetigt_gilt_fuer_diesen_Schritt_und_dieses_Modell()
    {
        var schritte = Schritte();
        var batterie = schritte.Single(s => s.Id == "batterie");

        Namen.Bestaetige("lv-12", batterie, _t.Haupt.Dienste.Jetzt);

        var gewendet = Namen.Wende("lv-12", schritte);
        Assert.Equal(["batterie"], gewendet.Where(s => s.MenueStatus == RegelStatus.Bestaetigt).Select(s => s.Id));
        Assert.Equal(batterie with { MenueStatus = RegelStatus.Bestaetigt }, gewendet.Single(s => s.Id == "batterie"));
        Assert.Equal(_t.Haupt.Dienste.Jetzt, Namen.BestaetigtAm("lv-12", batterie));
        Assert.Null(Namen.BestaetigtAm("lv-15", batterie));
        Assert.DoesNotContain(Namen.Wende("lv-15", schritte), s => s.MenueStatus == RegelStatus.Bestaetigt);
    }

    [Fact]
    public void Zuruecknehmen_macht_den_Schritt_wieder_offen()
    {
        var batterie = Schritte().Single(s => s.Id == "batterie");
        Namen.Bestaetige("lv-12", batterie, _t.Haupt.Dienste.Jetzt);

        Namen.NimmZurueck("lv-12", batterie);

        Assert.Null(Namen.BestaetigtAm("lv-12", batterie));
    }

    [Fact]
    public void Heisst_das_Menue_in_neuen_Regeln_anders_gilt_die_Bestaetigung_nicht_mehr()
    {
        var batterie = Schritte().Single(s => s.Id == "batterie");
        Namen.Bestaetige("lv-12", batterie, _t.Haupt.Dienste.Jetzt);

        Assert.Null(Namen.BestaetigtAm("lv-12", batterie with { Seite = "Batt Set9" }));
        Assert.Null(Namen.BestaetigtAm("lv-12",
            batterie with { Felder = [.. batterie.Felder.Skip(1).Prepend(batterie.Felder[0] with { Name = "Anders" })] }));
        Assert.NotNull(Namen.BestaetigtAm("lv-12", batterie with { Grund = "Anderer Text" }));
    }

    // ---- Einrichtung ----

    [Fact]
    public void In_der_Einrichtung_bestaetigen()
    {
        var m = Einrichtung(_t.Lege());
        Assert.True(m.Aktuell.MenueOffen);
        Assert.Null(m.Aktuell.MenueBestaetigt);

        m.MenueBestaetigeCommand.Execute(null);

        Assert.False(m.Aktuell.MenueOffen);
        Assert.Equal("Am Gerät bestätigt am 15.06.2026", m.Aktuell.MenueBestaetigt);
        m.Oeffne("batterie");
        Assert.True(m.Aktuell.MenueOffen);
    }

    [Fact]
    public void Die_Bestaetigung_gilt_bei_der_naechsten_Anlage_mit_demselben_Modell()
    {
        Einrichtung(_t.Lege()).MenueBestaetigeCommand.Execute(null);

        Assert.False(Einrichtung(_t.Lege(name: "Zweite")).Aktuell.MenueOffen);
        Assert.True(Einrichtung(_t.Lege(Fuenfzehn, "Dritte")).Aktuell.MenueOffen);
    }

    [Fact]
    public void In_der_Einrichtung_zuruecknehmen()
    {
        var m = Einrichtung(_t.Lege());
        m.MenueBestaetigeCommand.Execute(null);

        m.MenueZuruecknehmenCommand.Execute(null);

        Assert.True(m.Aktuell.MenueOffen);
        Assert.Null(m.Aktuell.MenueBestaetigt);
        Assert.True(Einrichtung(_t.Lege(name: "Zweite")).Aktuell.MenueOffen);
    }

    // ---- Prüfung und Protokoll ----

    [Fact]
    public void Die_Pruefung_warnt_nicht_mehr_wenn_alle_Schritte_bestaetigt_sind()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        Assert.True(Assert.IsType<PruefungModell>(_t.Haupt.Inhalt).MenueUnbestaetigt);
        foreach (var schritt in Schritte())
        {
            Namen.Bestaetige("lv-12", schritt, _t.Haupt.Dienste.Jetzt);
        }

        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Anlage);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);

        Assert.False(Assert.IsType<PruefungModell>(_t.Haupt.Inhalt).MenueUnbestaetigt);
    }

    [Fact]
    public void Das_Protokoll_fuehrt_bestaetigte_Schritte_als_bestaetigt()
    {
        var anlage = _t.Lege();
        var batterie = Schritte().Single(s => s.Id == "batterie");
        Namen.Bestaetige("lv-12", batterie, _t.Haupt.Dienste.Jetzt);

        var daten = Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id);

        Assert.Equal(["batterie"],
            daten.Schritte.Where(s => s.Schritt.MenueStatus == RegelStatus.Bestaetigt).Select(s => s.Schritt.Id));
    }

    // ---- Im Fenster ----

    [AvaloniaFact]
    public void Der_Knopf_steht_beim_Hinweis_und_weicht_der_Bestaetigung()
    {
        var m = Einrichtung(_t.Lege());
        var fenster = _t.Zeige();
        Assert.Contains("Menüname noch nicht am Gerät bestätigt", fenster.Texte());

        fenster.Knopf("Stimmt so am Display").Command!.Execute(null);
        Testumgebung.Ruhe();

        Assert.DoesNotContain("Menüname noch nicht am Gerät bestätigt", fenster.Texte());
        Assert.Contains("Am Gerät bestätigt am 15.06.2026", fenster.Texte());
        fenster.Knopf("Stimmt nicht mehr");
        Assert.False(m.Aktuell.MenueOffen);
    }
}
