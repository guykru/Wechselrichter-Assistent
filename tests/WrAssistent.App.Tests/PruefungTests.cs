using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class PruefungTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    // Werte, die bei Testumgebung.Zwoelf ohne Abweichung sind.
    internal static void FuelleRichtig(PruefungModell m)
    {
        var soll = m.Sollwerte.ToDictionary(w => w.Id);
        foreach (var feld in m.Felder)
        {
            Gib(m, feld.Ziel.Id, soll[feld.Ziel.Id].Wert!);
        }
    }

    internal static void Gib(PruefungModell m, string id, string wert)
    {
        var feld = Feld(m, id);
        if (feld.HatAuswahl)
        {
            Assert.Contains(wert, feld.Auswahl);
            feld.Wahl = wert;
        }
        else
        {
            feld.Eingabe = wert;
            feld.Uebernimm();
        }
    }

    // Die Zustände für die Bilder.
    internal static void Bereite(Testumgebung t, string name)
    {
        var anlage = t.Lege(Testumgebung.Zwoelf with { Generator = name == "pruefung" }, name == "pruefung-umstellen" ? "Haus Geprüft" : "Haus Bestand", Anlagenart.Bestand, "Stäfa");
        if (name == "pruefung")
        {
            t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "arbeitsmodus", "Zero Export To CT", t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
        }

        t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        var m = (PruefungModell)t.Haupt.Inhalt!;
        if (name == "pruefung-ordnung")
        {
            FuelleRichtig(m);
        }

        if (name == "pruefung-umstellen")
        {
            FuelleRichtig(m);
            Gib(m, "signalinsel", "aus");
            m.Vorschlaege.Single().AnnehmenCommand.Execute(null);
        }

        if (name == "pruefung-nochmals")
        {
            t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "netzladung.strom.inbetriebnahme", "40",
                t.Haupt.Dienste.Jetzt, Herkunft.Abgetippt));
            FuelleRichtig(m);
            var a = t.Oeffne(anlage);
            a.Modelle.Single(w => w.Id == "lv-15").Gewaehlt = true;
            t.Haupt.OeffneReiter(ReiterId.Pruefung);
            Feld((PruefungModell)t.Haupt.Inhalt!, "batterie.schwach").Eingabe = "108";
        }

        if (name != "pruefung")
        {
            return;
        }

        Gib(m, "batterie.kapazitaet", "200");
        Gib(m, "batterie.ladestrom", "240");
        Gib(m, "batterie.entladestrom", "100");
        Gib(m, "batterie.schwach", "20");
        Gib(m, "nutzungszeiten.soc", "abc");
        Gib(m, "signalinsel", "aus");
        Gib(m, "netzcode", "Anderer Netzcode");
        Gib(m, "modbus.adresse", "00");
        m.Vorschlaege[0].AnnehmenCommand.Execute(null);
        m.Vorschlaege[1].AblehnenCommand.Execute(null);
        m.Vorschlaege[1].Begruendung = "Netzbetreiber klärt noch";
    }

    internal static Pruefwert Feld(PruefungModell m, string id) => m.Felder.Single(f => f.Ziel.Id == id);

    private PruefungModell Pruefe(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        return Assert.IsType<PruefungModell>(_t.Haupt.Inhalt);
    }

    private PruefungModell Pruefe(Eckdaten? eckdaten = null) => Pruefe(_t.Lege(eckdaten, art: Anlagenart.Bestand));

    private (Anlage Anlage, PruefungModell Pruefung) MitVorgesehenemStrom()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }, art: Anlagenart.Bestand);
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "180";
        zeile.Uebernimm();
        return (anlage, Pruefe(anlage));
    }

    [AvaloniaFact]
    public void Bei_der_Anlage_eingetippter_Wert_gilt_nicht_als_abgelesen()
    {
        var (anlage, m) = MitVorgesehenemStrom();

        var feld = Feld(m, "batterie.ladestrom");
        Assert.Equal("", feld.Eingabe);
        Assert.Contains("Bei der Anlage eingetragen: 180\u00a0A. Lies den Wert am Gerät ab.", feld.Hinweis);
        Assert.StartsWith("0 von", m.Eingabestand);
        Assert.DoesNotContain("batterie.ladestrom", Pruefstand.Lies(_t.Haupt.Dienste, anlage)!.Ist.Keys);
        Assert.False(feld.Nochmals);
    }

    [AvaloniaFact]
    public void Das_Einstellprotokoll_kennt_den_Wert_als_vorgesehen()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" });
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "180";
        zeile.Uebernimm();

        var daten = Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id);

        Assert.Equal("180", Assert.Single(daten.Ist).Wert);
        Assert.Equal(["batterie.ladestrom"], daten.Vorgesehen);
    }

    [AvaloniaFact]
    public void Derselbe_Wert_in_der_Pruefung_abgelesen_zaehlt()
    {
        var (anlage, m) = MitVorgesehenemStrom();

        Gib(m, "batterie.ladestrom", "180");

        Assert.StartsWith("1 von", m.Eingabestand);
        m = Pruefe(anlage);
        Assert.Equal("180", Feld(m, "batterie.ladestrom").Eingabe);
        Assert.DoesNotContain("Bei der Anlage eingetragen", Feld(m, "batterie.ladestrom").Hinweis);
    }

    [AvaloniaFact]
    public void Leeres_Feld_in_der_Pruefung_loescht_den_vorgesehenen_Wert_nicht()
    {
        var (anlage, m) = MitVorgesehenemStrom();
        var feld = Feld(m, "batterie.ladestrom");

        feld.Eingabe = "17";
        feld.Eingabe = "";
        feld.Uebernimm();

        Assert.Null(feld.Fehler);
        Assert.Equal("180", _t.Speicher.Istwerte(anlage.Id).Single().Wert);
        Assert.Equal("180", _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge").Eingabe);
        Assert.StartsWith("0 von", Pruefe(anlage).Eingabestand);
    }

    [AvaloniaFact]
    public void In_der_Einrichtung_bestaetigter_Wert_zaehlt()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
        var zeile = _t.Oeffne(anlage).Sollwerte.First(z => z.Feld == "Max A Charge");
        zeile.Eingabe = "180";
        zeile.Uebernimm();
        Assert.DoesNotContain("batterie.ladestrom", Pruefstand.Lies(_t.Haupt.Dienste, anlage)!.Ist.Keys);

        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Einrichtung);
        var e = Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
        Assert.Equal("batterie", e.Aktuell.Id);
        Assert.Equal("180", e.Aktuell.Felder.Single(f => f.Name == "Max A Charge").Eingabe);
        e.Aktuell.Felder.Single(f => f.Name == "Max A Discharge").Eingabe = "180";
        e.Bestaetige();

        Assert.Equal("180", Pruefstand.Lies(_t.Haupt.Dienste, anlage)!.Ist["batterie.ladestrom"]);
    }

    [AvaloniaFact]
    public void Eingabe_mit_Komma()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        var m = Pruefe(anlage);
        var fenster = _t.Zeige();
        var feld = fenster.Sichtbar<TextBox>().Single(b => AutomationProperties.GetName(b) == "Q1 in %");

        feld.Focus();
        fenster.KeyTextInput("43,6");
        Assert.Empty(_t.Speicher.Istwerte(anlage.Id));
        fenster.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("43.6", _t.Speicher.Istwerte(anlage.Id).Single().Wert);
        Assert.Null(Feld(m, "qu.q1").Fehler);
        Assert.DoesNotContain("qu.q1", m.NichtGeprueft);

        feld.Text = "abc";
        Testumgebung.Ruhe();
        Assert.Contains(fenster.Texte(), x => x.StartsWith("Das ist keine gültige Zahl."));
        Assert.Contains("qu.q1", m.NichtGeprueft);
        Assert.NotNull(_t.Haupt.Ungespeichert);
        Assert.False(m.BerichtCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Ablehnen_braucht_Grund()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        var m = Pruefe(anlage);
        Gib(m, "batterie.schwach", "20");
        var fenster = _t.Zeige();
        var karte = Assert.Single(m.Vorschlaege);

        fenster.Knopf("Ablehnen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Warum nicht? Die Begründung steht im Prüfbericht.", fenster.Texte());
        Assert.Equal(Entscheid.Offen, karte.Entscheid);

        karte.Begruendung = "  ";
        fenster.Knopf("Ablehnung speichern").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Ohne Begründung lässt sich der Vorschlag nicht ablehnen.", fenster.Texte());
        Assert.Equal(Entscheid.Offen, karte.Entscheid);
        Assert.DoesNotContain(_t.Speicher.Entscheidungen(anlage.Id), e => e.Entscheid != Entscheid.Offen);

        karte.Begruendung = "Wunsch des Kunden";
        Assert.NotNull(_t.Haupt.Ungespeichert);
        karte.AblehnenCommand.Execute(null);
        Assert.Equal((Entscheid.Abgelehnt, "Wunsch des Kunden"),
            _t.Speicher.Entscheidungen(anlage.Id).Select(e => (e.Entscheid, e.Begruendung)).Single());
        Assert.Null(_t.Haupt.Ungespeichert);
        Assert.Contains("1 von 1 entschieden", m.Zusammenfassung);
    }

    [AvaloniaFact]
    public void Nichts_uebersehen()
    {
        var m = Pruefe();
        var fenster = _t.Zeige();
        Assert.Equal("Noch nichts geprüft", m.Titel);
        Assert.DoesNotContain("Alles in Ordnung", fenster.Texte());

        FuelleRichtig(m);
        Testumgebung.Ruhe();
        Assert.Empty(m.NichtGeprueft);
        Assert.Contains("Alles in Ordnung", fenster.Texte());

        // Jedes einzelne fehlende Feld nimmt die Entwarnung zurück und wird beim Namen genannt.
        foreach (var feld in m.Felder)
        {
            var soll = m.Sollwerte.Single(w => w.Id == feld.Ziel.Id).Wert!;
            if (feld.HatAuswahl)
            {
                feld.Wahl = Pruefwert.NichtAbgelesen;
            }
            else
            {
                feld.Eingabe = "";
                feld.Uebernimm();
            }

            Assert.Equal([feld.Ziel.Id], m.NichtGeprueft);
            Assert.Equal("Noch nicht alles geprüft", m.Titel);
            Assert.Contains(feld.Name, Assert.Single(m.Luecken).Text);
            Gib(m, feld.Ziel.Id, soll);
            Assert.Equal("Alles in Ordnung", m.Titel);
        }
    }

    // Was der Installateur nicht selbst ablesen kann oder wofür die Regel fehlt, verhindert die Entwarnung auch.
    [Theory]
    [InlineData("lv-15", "lv-5", 4, 9600, false, "batterie.ladestrom")]
    [InlineData("lv-12", "lv-5", 4, 0, false, "solar.max")]
    [InlineData("hv-20", "hv-5", 8, 20000, false, "netzladung.strom.betrieb")]
    public void Ohne_Regel_keine_Entwarnung(string modell, string batterie, int module, int wp, bool weiterer, string id)
    {
        var m = Pruefe(new Eckdaten(modell, batterie, module, wp, 0.92m, weiterer, false));
        foreach (var feld in m.Felder)
        {
            Gib(m, feld.Ziel.Id, m.Sollwerte.Single(w => w.Id == feld.Ziel.Id).Wert ?? "50");
        }

        Assert.Empty(m.Vorschlaege);
        Assert.Contains(id, m.NichtGeprueft);
        Assert.Equal("Noch nicht alles geprüft", m.Titel);
        Assert.NotEmpty(m.Luecken);
    }

    // Jeder prüfbare Sollwert hat genau ein Feld, bei jedem Gerät.
    [Fact]
    public void Kein_Ziel_ohne_Eingabe()
    {
        var modul = _t.Haupt.Dienste.Modul;
        foreach (var modell in modul.Modelle)
        {
            var batterie = modul.Batterien.First(b => b.Art == modell.Art);
            var m = Pruefe(new Eckdaten(modell.Id, batterie.Id, 4, 9600, 0.92m, true, false));

            var erwartet = m.Sollwerte.Select(w => w.Id).Where(id => id != "netzladung.strom.inbetriebnahme");
            Assert.Equal(erwartet.Order(), m.Felder.Select(f => f.Ziel.Id).Order());
            Assert.Equal(m.Felder.Count, m.Felder.Select(f => f.Name).Distinct().Count());
            Assert.All(m.Felder, f => Assert.NotEmpty(f.Ziel.Ort));
        }
    }

    [Fact]
    public void Ausgelesen_bleibt_erkennbar_bis_man_tippt()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "batterie.schwach", "10", _t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "arbeitsmodus", "Selling First", _t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
        var m = Pruefe(anlage);

        Assert.StartsWith("Vom Gerät gelesen", Feld(m, "batterie.schwach").Herkunft);
        Assert.Equal("Selling First", Feld(m, "arbeitsmodus").Wahl);
        Assert.Equal("arbeitsmodus", Assert.Single(m.Vorschlaege).Vorschlag.SollwertId);
        Assert.All(_t.Speicher.Istwerte(anlage.Id), i => Assert.Equal(Herkunft.Ausgelesen, i.Herkunft));

        Gib(m, "batterie.schwach", "11");
        Assert.Equal("", Feld(m, "batterie.schwach").Herkunft);
        Assert.Equal(Herkunft.Abgetippt, _t.Speicher.Istwerte(anlage.Id).Single(i => i.SollwertId == "batterie.schwach").Herkunft);
    }

    [Fact]
    public void Entscheid_gilt_nur_fuer_den_beurteilten_Wert()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        var m = Pruefe(anlage);
        Gib(m, "batterie.ladestrom", "100");
        m.Vorschlaege.Single().AblehnenCommand.Execute(null);
        m.Vorschlaege.Single().Begruendung = "Leistungsspitzen";
        m.Vorschlaege.Single().AblehnenCommand.Execute(null);

        // Unverändert bleibt der Entscheid auch beim nächsten Öffnen.
        _t.StarteNeu();
        m = Pruefe(anlage);
        Assert.Equal(Entscheid.Abgelehnt, m.Vorschlaege.Single().Entscheid);
        Assert.Equal("Leistungsspitzen", m.Vorschlaege.Single().Begruendung);

        // Ein anderer Wert, hier neu ausgelesen und nicht auf dieser Seite getippt.
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "batterie.ladestrom", "120", _t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
        m = Pruefe(anlage);
        Assert.Equal(Entscheid.Offen, m.Vorschlaege.Single().Entscheid);
        Assert.Empty(Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id).Entscheidungen);

        // Auch beim Tippen, und ebenso wenn sich der Sollwert ändert.
        m.Vorschlaege.Single().AnnehmenCommand.Execute(null);
        Gib(m, "batterie.ladestrom", "90");
        Assert.Equal(Entscheid.Offen, m.Vorschlaege.Single().Entscheid);
        m.Vorschlaege.Single().AnnehmenCommand.Execute(null);
        _t.Speicher.Speichere(anlage with { Eckdaten = anlage.Eckdaten with { Module = 2 } });
        Assert.Equal(Entscheid.Offen, Pruefe(anlage).Vorschlaege.Single(v => v.Vorschlag.SollwertId == "batterie.ladestrom").Entscheid);
    }

    [Theory]
    [InlineData("batterie.schwach", "-10")]
    [InlineData("batterie.schwach", "101")]
    [InlineData("batterie.schwach", "10 A")]
    [InlineData("batterie.ladestrom", "1.000")]
    [InlineData("modbus.adresse", "1.5")]
    [InlineData("modbus.adresse", "300")]
    [InlineData("netz.spannung", "230")]
    public void Unmoegliches_wird_nicht_gespeichert(string id, string text)
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        var m = Pruefe(anlage);

        Gib(m, id, text);

        Assert.NotNull(Feld(m, id).Fehler);
        Assert.Contains(id, m.NichtGeprueft);
        Assert.DoesNotContain(_t.Speicher.Istwerte(anlage.Id), i => i.Wert == text);
    }

    // Eine halbe oder falsche Eingabe über einem guten Wert darf nicht als «stimmt» durchgehen.
    [Fact]
    public void Ungueltig_ueberschrieben_gilt_als_ungeprueft()
    {
        var m = Pruefe();
        FuelleRichtig(m);

        Feld(m, "batterie.ladestrom").Eingabe = "24o";
        m.UebernimmEingaben();

        Assert.Equal(["batterie.ladestrom"], m.NichtGeprueft);
        Assert.Equal("Noch nicht alles geprüft", m.Titel);
    }

    [AvaloniaFact]
    public void Hinweise_und_Zusicherung_stehen_da()
    {
        Pruefe(Testumgebung.Zwoelf with { Generator = true });

        var texte = _t.Zeige().Texte();

        Assert.Contains("Die Regeln decken den Betrieb mit Generator nicht ab.", texte);
        Assert.Contains(texte, x => x.Contains("Die App ändert am Gerät nichts."));
        Assert.Contains(texte, x => x.Contains("Betrieb mit Generator"));
    }

    [Fact]
    public void Pruefung_nur_bei_bekanntem_Modell()
    {
        _t.Oeffne(_t.Lege());
        Assert.Contains(_t.Haupt.Reiter, r => r.Name == "Prüfung");

        _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { ModellId = AnlageModell.AnderesModell }));
        Assert.DoesNotContain(_t.Haupt.Reiter, r => r.Name == "Prüfung");
    }

    [Fact]
    public async Task Bericht_landet_im_gewaehlten_Ordner()
    {
        var m = Pruefe();
        Gib(m, "batterie.schwach", "20");
        var ziel = Path.Combine(_t.Ordner, "Bericht.pdf");
        File.WriteAllText(ziel, "alt");
        var dialoge = new Testdialoge { Pdf = ziel };
        _t.Haupt.Dialoge = dialoge;

        await m.BerichtCommand.ExecuteAsync(null);

        Assert.StartsWith("Pruefbericht_Haus-Beispiel_", dialoge.Vorschlag);
        Assert.Equal("%PDF"u8.ToArray(), File.ReadAllBytes(ziel)[..4]);
        Assert.Contains("Bericht.pdf", m.Berichtsmeldung);
        Assert.Null(m.Berichtsfehler);
        Assert.Equal(["Bericht.pdf"], Directory.GetFiles(_t.Ordner, "Bericht*").Select(Path.GetFileName));

        // Ein Fehler wird nie als Erfolg gemeldet und lässt nichts Halbes liegen.
        dialoge.Pdf = Path.Combine(_t.Ordner, "fehlt", "Bericht.pdf");
        await m.BerichtCommand.ExecuteAsync(null);
        Assert.NotNull(m.Berichtsfehler);
        Assert.Null(m.Berichtsmeldung);

        // Abgebrochen: gar nichts.
        dialoge.Pdf = null;
        await m.BerichtCommand.ExecuteAsync(null);
        Assert.Null(m.Berichtsfehler);
    }
}
