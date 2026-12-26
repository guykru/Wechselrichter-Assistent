using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

// Werte, für die es keine bestätigte Regel gibt: einmal gefragt, für dieselbe Kombination vorgeschlagen.
public sealed class VorgabenTests : IDisposable
{
    private static readonly Eckdaten Fuenfzehn = Testumgebung.Zwoelf with { ModellId = "lv-15" };

    private readonly Testumgebung _t = new(uhr: new Testuhr());

    public void Dispose() => _t.Dispose();

    private EinrichtungModell Oeffne(Eckdaten e, string schritt = "batterie")
    {
        _t.Haupt.OeffneAnlage(_t.Lege(e, erledigt: 1).Id, ReiterId.Einrichtung);
        var m = (EinrichtungModell)_t.Haupt.Inhalt!;
        m.Oeffne(schritt);
        return m;
    }

    private static Feldeingabe Feld(EinrichtungModell m, string name) => m.Aktuell.Felder.Single(f => f.Name == name);

    private void Merke(string id = "batterie.ladestrom", string wert = "180", string modell = "lv-15",
        string batterie = "lv-5", int module = 4) =>
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe(modell, batterie, module, id, wert, _t.Haupt.Dienste.Jetzt));

    [AvaloniaFact]
    public void Gefragt_gespeichert_und_vorgeschlagen()
    {
        var m = Oeffne(Fuenfzehn);
        Assert.Contains(_t.Zeige().Texte(), x => x.Contains("Welche Werte stellst du ein?")
            && x.Contains("keine bestätigten Werte aus der Anleitung"));
        Feld(m, "Max A Charge").Eingabe = "180";
        Feld(m, "Max A Discharge").Eingabe = "200";
        Assert.Empty(_t.Haupt.Dienste.Vorgaben.Alle());
        m.Bestaetige();

        Assert.Equal(
        [
            ("lv-15", "lv-5", 4, "batterie.entladestrom", "200"),
            ("lv-15", "lv-5", 4, "batterie.ladestrom", "180"),
        ], _t.Haupt.Dienste.Vorgaben.Alle().Select(v => (v.ModellId, v.BatterieId, v.Module, v.SollwertId, v.Wert)));

        // Die nächste gleiche Anlage: nur ein Vorschlag, eingetragen ist nichts.
        m = Oeffne(Fuenfzehn);
        var feld = Feld(m, "Max A Charge");
        Assert.Equal(("", "offen"), (feld.Eingabe, feld.Anzeigewert));
        Assert.Contains("Zuletzt von dir eingestellt am 15.06.2026: 180 A", _t.Zeige().Texte());
        Assert.Null(m.Ungespeichert);
        m.Bestaetige();
        Assert.Equal("batterie", m.Aktuell.Id);
        Assert.Empty(_t.Speicher.Istwerte(_t.Haupt.Gewaehlt!.Id));

        feld.UebernimmVorgabeCommand.Execute(null);
        Assert.Equal("180", feld.Eingabe);
        Assert.False(feld.ZeigtVorgabe);
        Assert.Empty(_t.Speicher.Istwerte(_t.Haupt.Gewaehlt!.Id));
        Feld(m, "Max A Discharge").Eingabe = "210";
        Assert.Equal("200", _t.Haupt.Dienste.Vorgaben.Lies("lv-15", "lv-5", 4, "batterie.entladestrom")!.Wert);
        m.Bestaetige();
        Assert.Equal("210", _t.Haupt.Dienste.Vorgaben.Lies("lv-15", "lv-5", 4, "batterie.entladestrom")!.Wert);
    }

    [Theory]
    [InlineData("lv-15", "lv-5", 3)]
    [InlineData("lv-15", "lv-16", 4)]
    [InlineData("lv-12", "lv-5", 3)]
    public void Nie_fuer_eine_andere_Kombination(string modell, string batterie, int module)
    {
        Merke();

        var m = Oeffne(Fuenfzehn with { ModellId = modell, BatterieId = batterie, Module = module });

        Assert.True(Feld(m, "Max A Charge").IstOffen);
        Assert.All(m.Aktuell.Felder, f => Assert.Null(f.Vorgabe));
    }

    // Mit Regel gilt die Regel, auch wenn von früher etwas gemerkt ist. Der cos φ kommt vom Netzbetreiber.
    [Fact]
    public void Nur_offene_Werte_dieser_Kombination()
    {
        Merke(modell: "lv-12");
        Merke("qu.q1", "50", "lv-12");
        var m = Oeffne(Testumgebung.Zwoelf with { CosPhi = null });
        Assert.Null(Feld(m, "Max A Charge").Vorgabe);
        m.Bestaetige();
        m.Oeffne("cosphi");
        Assert.Contains(m.Aktuell.Felder, f => f.IstOffen);
        Assert.All(m.Aktuell.Felder, f => Assert.Null(f.Vorgabe));
        foreach (var f in m.Aktuell.OffeneFelder)
        {
            f.Eingabe = "44";
        }

        m.Bestaetige();

        Assert.Equal(2, _t.Haupt.Dienste.Vorgaben.Alle().Count);
    }

    [Fact]
    public void Hochvolt_mit_zwanzig_Kilowatt()
    {
        var hv = new Eckdaten("hv-20", "hv-5", 4, 9600, 0.92m, false, false);
        var m = Oeffne(hv);
        foreach (var f in m.Aktuell.OffeneFelder)
        {
            f.Eingabe = "20";
        }

        Assert.NotEmpty(m.Aktuell.OffeneFelder);
        m.Bestaetige();

        Assert.All(Oeffne(hv).Aktuell.OffeneFelder, f => Assert.Equal("20", f.Vorgabe!.Wert));
        Assert.All(Oeffne(hv with { Module = 5 }).Aktuell.OffeneFelder, f => Assert.Null(f.Vorgabe));
    }

    // Ein Vorschlag über der Grenze des Geräts läuft durch dieselbe Prüfung wie Getipptes.
    [Fact]
    public void Grenze_des_Geraets_gilt_auch_fuer_den_Vorschlag()
    {
        Merke(wert: "300");
        var m = Oeffne(Fuenfzehn);
        var feld = Feld(m, "Max A Charge");

        feld.UebernimmVorgabeCommand.Execute(null);

        Assert.Contains("höchstens", feld.Fehler);
    }

    [AvaloniaFact]
    public void In_der_Pruefung_nur_ein_Hinweis()
    {
        Merke();
        var anlage = _t.Lege(Fuenfzehn, art: Anlagenart.Bestand);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        var m = (PruefungModell)_t.Haupt.Inhalt!;

        Assert.Contains(_t.Zeige().Texte(),
            x => x.Contains("Zuletzt von dir eingestellt am 15.06.2026: 180 A") && x.Contains("kein Sollwert"));
        Assert.Equal("", PruefungTests.Feld(m, "batterie.ladestrom").Eingabe);
        Assert.Contains("batterie.ladestrom", m.NichtGeprueft);

        // Auch derselbe Wert am Gerät ist damit nicht geprüft.
        PruefungTests.Gib(m, "batterie.ladestrom", "180");
        Assert.Contains("batterie.ladestrom", m.NichtGeprueft);
        Assert.DoesNotContain("Max A Charge", m.Richtige);
    }

    [AvaloniaFact]
    public void Gemerkte_Werte_ansehen_und_loeschen()
    {
        _t.Oeffne(_t.Lege());
        var fenster = _t.Zeige();
        Assert.DoesNotContain(fenster.Sichtbar<Button>(), b => (b.Content as string ?? "").StartsWith("Gemerkte Werte"));
        Merke();
        Merke("netzladung.strom.inbetriebnahme", "20", "hv-20", "hv-5", 6);

        var m = _t.Oeffne(_t.Speicher.Alle().Single());
        Testumgebung.Ruhe();
        fenster.Knopf("Gemerkte Werte ansehen (2)").Command!.Execute(null);
        Testumgebung.Ruhe();

        Assert.Contains("Max A Charge: 180 A", fenster.Texte());
        Assert.Contains("Grid Charge, A: 20 A", fenster.Texte());
        Assert.Contains(fenster.Texte(), x => x.Contains("4 Module zu 5.1 kWh") && x.Contains("15.06.2026"));
        m.GemerkteWerte.Single(g => g.Titel.StartsWith("Max A Charge")).Loesche.Execute(null);
        Assert.Equal(2, _t.Haupt.Dienste.Vorgaben.Alle().Count);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Equal("hv-20", _t.Haupt.Dienste.Vorgaben.Alle().Single().ModellId);
        Assert.Single(m.GemerkteWerte);
    }

    // Für vier Module getippt, jetzt sind es drei: nicht als heutiger Wert zeigen.
    [AvaloniaFact]
    public void Eckdaten_zeigen_alte_offene_Werte_nicht_als_aktuell()
    {
        var anlage = _t.Lege(Fuenfzehn);
        var m = _t.Oeffne(anlage);
        m.Sollwerte.First(z => z.Feld == "Max A Charge").Eingabe = "180";
        m.UebernimmEingaben();
        m.WenigerModuleCommand.Execute(null);
        _t.StarteNeu();

        m = _t.Oeffne(anlage);
        var zeile = m.Sollwerte.First(z => z.Feld == "Max A Charge");
        Assert.Equal(("", ""), (zeile.Eingabe, zeile.Zustand));
        Assert.Contains(_t.Zeige().Texte(), x => x.Contains("Mit anderen Eckdaten gespeichert: 180 A"));

        // Denselben Wert nochmals eingetippt gilt er.
        zeile.Eingabe = "180";
        m.UebernimmEingaben();
        m.Aktualisiere();
        zeile = m.Sollwerte.First(z => z.Feld == "Max A Charge");
        Assert.Equal(("180", false), (zeile.Eingabe, zeile.IstAlt));
    }

    // Die Einrichtung speichert erst beim Bestätigen. Beim Verlassen fragt die App nach.
    [AvaloniaFact]
    public void Getipptes_geht_beim_Verlassen_nicht_still_verloren()
    {
        var m = Oeffne(Fuenfzehn);
        var fenster = _t.Zeige();
        fenster.Sichtbar<TextBox>().First().Focus();
        fenster.KeyTextInput("18");
        Testumgebung.Ruhe();

        _t.Haupt.OeffneReiter(ReiterId.Anlage);

        Assert.Equal("Seite trotzdem verlassen?", _t.Haupt.Rueckfrage!.Titel);
        Assert.Empty(_t.Speicher.Istwerte(_t.Haupt.Gewaehlt!.Id));
        _t.Haupt.Rueckfrage.Nein.Execute(null);
        Assert.Same(m, _t.Haupt.Inhalt);
        Assert.Equal("18", Feld(m, "Max A Charge").Eingabe);
    }
}
