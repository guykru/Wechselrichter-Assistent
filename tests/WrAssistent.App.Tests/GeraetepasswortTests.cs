using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

// Das Passwort hier ist erfunden. Das echte steht nur in der Anleitung und kommt nie ins Repository.
public sealed class GeraetepasswortTests : IDisposable
{
    private const string Erfunden = "nur-zum-Testen";

    private readonly Testtresor _tresor = new();
    private readonly Testumgebung _t;

    public GeraetepasswortTests() => _t = new Testumgebung(uhr: new Testuhr(), geraetetresor: _tresor);

    public void Dispose() => _t.Dispose();

    private Geraetepasswortfeld InEinstellungen()
    {
        _t.Haupt.OeffneBereich(BereichId.Einstellungen);
        return ((EinstellungenModell)_t.Haupt.Inhalt!).Geraetepasswort!;
    }

    private EinrichtungModell Einrichtung()
    {
        _t.Haupt.OeffneAnlage(_t.Lege().Id, ReiterId.Einrichtung);
        return (EinrichtungModell)_t.Haupt.Inhalt!;
    }

    private static void Speichere(Geraetepasswortfeld feld, string passwort)
    {
        feld.Eingabe = passwort;
        feld.SpeichernCommand.Execute(null);
    }

    // Ablage

    [Fact]
    public void Es_ueberlebt_einen_Neustart_und_laesst_sich_vergessen()
    {
        new Geraetepasswort(_tresor).Merke(Erfunden);
        var danach = new Geraetepasswort(_tresor);
        Assert.Equal(Erfunden, danach.Lies());

        danach.Vergiss();

        Assert.Null(danach.Lies());
        Assert.Null(new Geraetepasswort(_tresor).Lies());
        Assert.DoesNotContain(Erfunden, _tresor.Passwort ?? "");
    }

    [Fact]
    public void Die_App_bringt_kein_Passwort_mit()
    {
        Assert.Null(_t.Haupt.Dienste.Geraetepasswort.Lies());
        Assert.True(Einrichtung().Geraetepasswort!.ZeigtEingabe);
    }

    [Fact]
    public void Datenbank_und_Backup_kennen_es_nicht()
    {
        Speichere(Einrichtung().Geraetepasswort!, Erfunden);
        Assert.Equal(Erfunden, _tresor.Passwort);

        var ziel = Directory.CreateDirectory(Path.Combine(_t.Ordner, "ziel")).FullName;
        var backup = _t.Haupt.Dienste.Sicherung.Erstelle(ziel, "Backup-zum-Testen");
        var zweiter = Path.Combine(_t.Ordner, "zweiter");
        new Wiederherstellung(new Testuhr()).StelleWiederHer(backup.Pfad!, "Backup-zum-Testen", zweiter);

        foreach (var datei in Directory.GetFiles(_t.Ordner, "*", SearchOption.AllDirectories))
        {
            using var strom = new FileStream(datei, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var speicher = new MemoryStream();
            strom.CopyTo(speicher);
            Assert.True(speicher.ToArray().AsSpan().IndexOf("nur-zum-Testen"u8) < 0, $"Steht in {datei}");
        }
    }

    // Einrichtung

    [Fact]
    public void Bei_der_Sperre_steht_es_offen_da_bei_den_anderen_Schritten_auf_Wunsch()
    {
        _tresor.Passwort = Erfunden;
        var m = Einrichtung();
        var feld = m.Geraetepasswort!;
        Assert.Equal("sperre", m.Aktuell.Id);
        Assert.True(feld.ZeigtWert);
        Assert.Equal(Erfunden, feld.Gespeichert);

        m.Oeffne("batterie");
        Assert.False(feld.Offen);
        Assert.False(feld.ZeigtWert);
        Assert.Null(feld.Gespeichert);

        // Das Gerät sperrt nach einigen Minuten von selbst.
        feld.OeffnenCommand.Execute(null);
        Assert.Equal(Erfunden, feld.Gespeichert);
        feld.SchliessenCommand.Execute(null);
        Assert.False(feld.ZeigtWert);

        m.Oeffne("sperre");
        Assert.True(feld.ZeigtWert);
    }

    [Fact]
    public void Einmal_eingetippt_steht_es_bei_der_naechsten_Anlage()
    {
        var feld = Einrichtung().Geraetepasswort!;
        Speichere(feld, $" {Erfunden} ");
        Assert.True(feld.ZeigtWert);
        Assert.Equal("", feld.Eingabe);

        Assert.Equal(Erfunden, Einrichtung().Geraetepasswort!.Gespeichert);
    }

    [Fact]
    public void Eine_halbe_Eingabe_geht_beim_Blaettern_und_Verlassen_nicht_verloren()
    {
        var m = Einrichtung();
        m.Geraetepasswort!.Eingabe = "halb";
        m.Oeffne("batterie");

        Assert.True(m.Geraetepasswort.ZeigtEingabe);
        Assert.Equal("halb", m.Geraetepasswort.Eingabe);
        Assert.Contains("Gerätepasswort", m.Ungespeichert);
        _t.Haupt.OeffneBereich(BereichId.Einstellungen);
        Assert.NotNull(_t.Haupt.Rueckfrage);
    }

    // Eingabe

    [Fact]
    public void Leer_wird_nicht_gespeichert()
    {
        var feld = InEinstellungen();
        feld.OeffnenCommand.Execute(null);
        Speichere(feld, "  ");
        Assert.NotNull(feld.Fehler);
        Assert.Null(_tresor.Passwort);
        feld.Eingabe = "x";
        Assert.Null(feld.Fehler);
    }

    [Fact]
    public void Scheitert_das_Speichern_bleibt_die_Eingabe_und_das_bisherige_gilt()
    {
        _tresor.Passwort = Erfunden;
        var feld = InEinstellungen();
        feld.OeffnenCommand.Execute(null);
        feld.AendernCommand.Execute(null);
        _tresor.Defekt = true;
        Speichere(feld, "anderes");

        Assert.Contains("Nicht gespeichert", feld.Fehler);
        Assert.DoesNotContain("anderes", feld.Fehler);
        Assert.True(feld.ZeigtEingabe);
        Assert.Equal("anderes", feld.Eingabe);
        feld.AbbrechenCommand.Execute(null);
        Assert.True(feld.ZeigtWert);
        Assert.Equal(Erfunden, feld.Gespeichert);
        Assert.Equal(Erfunden, _t.Haupt.Dienste.Geraetepasswort.Lies());
    }

    [Fact]
    public void In_den_Einstellungen_zuerst_verdeckt_dann_aendern_und_loeschen()
    {
        _tresor.Passwort = Erfunden;
        var feld = InEinstellungen();
        Assert.False(feld.Offen);
        Assert.Null(feld.Gespeichert);

        feld.OeffnenCommand.Execute(null);
        feld.AendernCommand.Execute(null);
        Speichere(feld, "anderes");
        Assert.Equal("anderes", _tresor.Passwort);

        feld.LoeschenCommand.Execute(null);
        Assert.Equal("anderes", feld.Gespeichert);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        Assert.True(feld.ZeigtEingabe);
        Assert.Null(_t.Haupt.Dienste.Geraetepasswort.Lies());
    }

    [Fact]
    public void Ohne_Tresor_sagt_die_App_dass_es_nur_bis_zum_Schliessen_gilt()
    {
        Assert.Contains("Backup", InEinstellungen().Hinweis);
        using var t = new Testumgebung(geraetetresor: new Sitzungstresor());
        t.Haupt.OeffneBereich(BereichId.Einstellungen);
        Assert.Contains("nächsten Start", ((EinstellungenModell)t.Haupt.Inhalt!).Geraetepasswort!.Hinweis);
    }

    // Demo

    [AvaloniaFact]
    public async Task Die_Demo_zeigt_das_echte_nie()
    {
        _tresor.Passwort = Erfunden;
        var fenster = _t.Zeige();
        _t.Haupt.OeffneBereich(BereichId.Einstellungen);
        Testumgebung.Ruhe();
        Assert.True(fenster.Finde<Border>("Passwortkarte").IsEffectivelyVisible);

        await DemomodusTests.Schalte(_t, Demoschritt.Einschalten);

        Assert.Null(_t.Haupt.Dienste.Geraetepasswort.Lies());
        _t.Haupt.OeffneBereich(BereichId.Einstellungen);
        Testumgebung.Ruhe();
        Assert.Null(((EinstellungenModell)_t.Haupt.Inhalt!).Geraetepasswort);
        Assert.DoesNotContain(fenster.Sichtbar<Border>(), b => b.Name == "Passwortkarte");
        Assert.Null(Einrichtung().Geraetepasswort);
        Assert.Equal(Erfunden, _tresor.Passwort);
    }

    // Fenster

    [AvaloniaFact]
    public void Das_Fenster_zeigt_es_beim_ersten_Schritt()
    {
        _tresor.Passwort = Erfunden;
        var fenster = _t.Zeige();
        var m = Einrichtung();
        Testumgebung.Ruhe();
        Assert.Contains(Erfunden, fenster.Texte());

        m.Oeffne("batterie");
        Testumgebung.Ruhe();
        Assert.DoesNotContain(Erfunden, fenster.Texte());
        fenster.Knopf("Gerätepasswort anzeigen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains(Erfunden, fenster.Texte());
    }
}
