using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using SkiaSharp;
using UglyToad.PdfPig;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.Tests;

// Alle Firmendaten sind erfunden.
public sealed class EinstellungenTests : IDisposable
{
    private static readonly Eckdaten Fuenfzehn = Testumgebung.Zwoelf with { ModellId = "lv-15" };

    private readonly Testuhr _uhr = new();
    private readonly Testumgebung _t;

    public EinstellungenTests() => _t = new Testumgebung(uhr: _uhr);

    public void Dispose() => _t.Dispose();

    private string Laptopdatei => Path.Combine(_t.Ordner, "laptop.json");

    private EinstellungenModell Oeffne()
    {
        _t.Haupt.OeffneBereich(BereichId.Einstellungen);
        return Assert.IsType<EinstellungenModell>(_t.Haupt.Inhalt);
    }

    private void Merke(string wert = "180", string modell = "lv-15", string id = "batterie.ladestrom") =>
        _t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe(modell, "lv-5", 4, id, wert, _t.Haupt.Dienste.Jetzt));

    private static void Waehle(IReadOnlyList<Wahl> auswahl, string titel) => auswahl.Single(w => w.Titel == titel).Gewaehlt = true;

    private static string PdfText(string pfad)
    {
        using var pdf = PdfDocument.Open(pfad);
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
    }

    // Firmendaten

    [Fact]
    public async Task Firmendaten_stehen_im_gespeicherten_Protokoll()
    {
        var m = Oeffne();
        m.Firma.Name = "Muster Solar AG";
        m.Firma.Telefon = "000 000 00 00";
        Assert.True(_t.Haupt.Dienste.Firma.Lies().IstLeer);
        _t.Haupt.UebernimmEingaben();
        Assert.Equal("Muster Solar AG", _t.Haupt.Dienste.Firma.Lies().Name);

        _t.StarteNeu();
        Assert.Equal("000 000 00 00", Oeffne().Firma.Telefon);

        var ziel = Path.Combine(_t.Ordner, "protokoll.pdf");
        _t.Haupt.Dialoge = new Testdialoge { Pdf = ziel };
        _t.Haupt.OeffneAnlage(_t.Lege().Id, ReiterId.Protokoll);
        await ((AbschlussModell)_t.Haupt.Inhalt!).SpeicherePdfCommand.ExecuteAsync(null);

        Assert.StartsWith("Muster Solar AG 000 000 00 00", PdfText(ziel));
    }

    [AvaloniaFact]
    public async Task Logo_waehlen_und_entfernen()
    {
        _t.Haupt.Dialoge = new Testdialoge { Logo = Testbild.Schreibe(_t.Ordner, "logo.jpg", SKColors.SteelBlue) };
        var m = Oeffne();

        await m.Firma.LogoWaehlenCommand.ExecuteAsync(null);

        Assert.NotNull(_t.Haupt.Dienste.Firma.Lies().Logo);
        Assert.NotNull(m.Firma.Logobild);
        Assert.NotNull(Oeffne().Firma.Logobild);

        m = Oeffne();
        m.Firma.LogoEntfernenCommand.Execute(null);

        Assert.Null(_t.Haupt.Dienste.Firma.Lies().Logo);
        Assert.Null(m.Firma.Logobild);
    }

    [Fact]
    public async Task Unbrauchbares_Logo_laesst_das_bisherige_stehen()
    {
        var pfad = Path.Combine(_t.Ordner, "logo.png");
        File.WriteAllText(pfad, "kein Bild");
        _t.Haupt.Dienste.Firma.Speichere(Firma.Leer with { Name = "Muster Solar AG" });
        _t.Haupt.Dialoge = new Testdialoge { Logo = pfad };
        var m = Oeffne();

        await m.Firma.LogoWaehlenCommand.ExecuteAsync(null);

        Assert.Contains("PNG oder JPEG", m.Firma.Fehler);
        Assert.Equal("Muster Solar AG", _t.Haupt.Dienste.Firma.Lies().Name);
    }

    // Demo

    [Fact]
    public void Demo_zeigt_nie_die_echten_Firmendaten_und_nie_den_echten_Ordner()
    {
        _t.Haupt.Dienste.Firma.Speichere(Firma.Leer with { Name = "Echte Firma" });
        _t.Haupt.SpeichereLaptop(l => l with { Dunkel = true, PdfOrdner = _t.Ordner, Namensform = Dateinamenform.Datum });
        var d = _t.Haupt.Dienste;
        d.Demo.Baue(p => Demodaten.LegeAn(p, d.Modul, d.Uhr));
        _t.StarteNeu();

        Assert.True(_t.Haupt.IstDemo);
        var firma = Oeffne().Firma.Name;
        Assert.NotEmpty(firma);
        Assert.NotEqual("Echte Firma", firma);
        Assert.True(_t.Haupt.Laptop.Dunkel);
        Assert.Null(_t.Haupt.PdfOrdner);
        var anlage = _t.Haupt.Anlagen[0].Anlage;
        Assert.Equal(Dateinamenform.Art, Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id).Namensform);
    }

    // Eigene Standardwerte

    [Fact]
    public void Eigenen_Standardwert_aendern()
    {
        Merke();
        _uhr.Vor(TimeSpan.FromDays(3));
        var zeile = Assert.Single(Oeffne().Standardwerte);
        Assert.Equal("Max A Charge: 180 A", zeile.Titel.Replace('\u00a0', ' '));

        zeile.AendernCommand.Execute(null);
        zeile.Eingabe = "190";
        Assert.NotNull(_t.Haupt.Ungespeichert);
        zeile.SpeichernCommand.Execute(null);

        var v = _t.Haupt.Dienste.Vorgaben.Alle().Single();
        Assert.Equal(("190", _t.Haupt.Dienste.Jetzt), (v.Wert, v.Zeit));
        Assert.Null(_t.Haupt.Ungespeichert);
        Assert.Contains("190", Assert.Single(((EinstellungenModell)_t.Haupt.Inhalt!).Standardwerte).Titel);

        // Er bleibt ein Vorschlag zu einem offenen Wert.
        var satz = Auswahl.Berechne(_t.Haupt.Dienste.Modul, Fuenfzehn);
        Assert.True(Vorgabewerte.Passt(satz.Werte.Single(w => w.Id == "batterie.ladestrom")));
    }

    [Theory]
    [InlineData("300", "höchstens")]
    [InlineData("abc", "keine gültige Zahl")]
    [InlineData("", "Trage")]
    [InlineData("0", "grösser als 0")]
    public void Unmoeglicher_Standardwert_wird_nicht_gespeichert(string eingabe, string meldung)
    {
        Merke();
        var zeile = Oeffne().Standardwerte.Single();
        zeile.AendernCommand.Execute(null);
        zeile.Eingabe = eingabe;

        zeile.SpeichernCommand.Execute(null);

        Assert.Contains(meldung, zeile.Fehler);
        Assert.True(zeile.Bearbeitet);
        Assert.Equal("180", _t.Haupt.Dienste.Vorgaben.Alle().Single().Wert);
        zeile.AbbrechenCommand.Execute(null);
        Assert.Null(_t.Haupt.Ungespeichert);
    }

    // Bei 12 kW mit vier Modulen gilt die Regel. Den gemerkten Wert beachtet die App nicht mehr.
    [Fact]
    public void Wo_es_eine_Regel_gibt_laesst_sich_nur_loeschen()
    {
        Merke(modell: "lv-12");
        Merke(modell: "gibt-es-nicht");
        var m = Oeffne();
        Assert.Equal(2, m.Standardwerte.Count);
        Assert.All(m.Standardwerte, z => Assert.False(z.KannAendern));

        m.Standardwerte[0].LoeschenCommand.Execute(null);
        Assert.Equal(2, _t.Haupt.Dienste.Vorgaben.Alle().Count);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Single(_t.Haupt.Dienste.Vorgaben.Alle());
        Assert.Single(m.Standardwerte);
    }

    // Laptop

    [Theory]
    [InlineData(null)]
    [InlineData("{kaputt")]
    [InlineData("null")]
    [InlineData("""{"Schrift":"Riesig"}""")]
    [InlineData("""{"Schrift":77}""")]
    public void Ohne_lesbare_Datei_gelten_die_Vorgaben(string? inhalt)
    {
        if (inhalt is not null)
        {
            File.WriteAllText(Laptopdatei, inhalt);
        }

        Assert.Equal(new Laptopwerte(), new Laptop(_t.Ordner).Lies());
    }

    [Fact]
    public void Ansicht_uebersteht_einen_Neustart_und_steht_nicht_in_der_Datenbank()
    {
        var vorher = _t.Haupt.Dienste.Einstellungen.Alle();
        var m = Oeffne();
        Waehle(m.Ansichten, "Dunkel");
        Waehle(m.Schriften, "Sehr gross");

        Assert.Equal(vorher, _t.Haupt.Dienste.Einstellungen.Alle());
        _t.StarteNeu();

        Assert.Equal((true, Schriftgroesse.SehrGross), (_t.Haupt.Laptop.Dunkel, _t.Haupt.Laptop.Schrift));
        m = Oeffne();
        Assert.Equal(["Dunkel", "Sehr gross"], m.Ansichten.Concat(m.Schriften).Where(w => w.Gewaehlt).Select(w => w.Titel));
    }

    [Fact]
    public void Laesst_sich_die_Datei_nicht_schreiben_bleibt_alles_beim_Alten()
    {
        Directory.CreateDirectory(Laptopdatei);
        var m = Oeffne();

        Waehle(m.Ansichten, "Dunkel");

        Assert.False(_t.Haupt.Laptop.Dunkel);
        Assert.NotNull(m.Laptopfehler);
        Assert.Equal("Hell", m.Ansichten.Single(w => w.Gewaehlt).Titel);
    }

    [AvaloniaFact]
    public void Fenster_folgt_der_Ansicht_sofort()
    {
        var m = Oeffne();
        var fenster = _t.Zeige();
        Assert.Equal(ThemeVariant.Light, fenster.ActualThemeVariant);
        var vorher = Titelhoehe();

        Waehle(m.Ansichten, "Dunkel");
        Waehle(m.Schriften, "Sehr gross");
        Testumgebung.Ruhe();

        Assert.Equal(ThemeVariant.Dark, fenster.ActualThemeVariant);
        Assert.Equal(1.3, Titelhoehe() / vorher, 2);

        double Titelhoehe()
        {
            var titel = fenster.Sichtbar<TextBlock>().First(b => b.Text == "Einstellungen" && b.Classes.Contains("titel-seite"));
            return titel.GetTransformedBounds()!.Value.Bounds.TransformToAABB(titel.GetTransformedBounds()!.Value.Transform).Height;
        }
    }

    // Auswahllisten liegen in einem eigenen Fenster und wüchsen sonst nicht mit.
    [AvaloniaFact]
    public void Auswahlliste_waechst_mit()
    {
        _t.Haupt.SpeichereLaptop(l => l with { Schrift = Schriftgroesse.SehrGross });
        var kunde = _t.LegeKunde();
        _t.Haupt.OeffneKunde(kunde.Id);
        ((KundeModell)_t.Haupt.Inhalt!).BesuchNotierenCommand.Execute(null);
        var liste = _t.Zeige().Sichtbar<ComboBox>().First();

        liste.IsDropDownOpen = true;
        Testumgebung.Ruhe();

        var eintrag = liste.ContainerFromIndex(0)!;
        Assert.Equal(1.3, eintrag.TransformToVisual(eintrag.GetVisualAncestors().Last())!.Value.M11, 2);
    }

    // PDF

    [Fact]
    public async Task Fester_Ordner_spart_das_Dateifenster_und_ueberschreibt_nichts()
    {
        var ordner = Directory.CreateDirectory(Path.Combine(_t.Ordner, "Protokolle")).FullName;
        var dialoge = new Testdialoge { Ordner = ordner };
        _t.Haupt.Dialoge = dialoge;
        await Oeffne().OrdnerWaehlenCommand.ExecuteAsync(null);
        _t.Haupt.OeffneAnlage(_t.Lege().Id, ReiterId.Protokoll);
        var m = (AbschlussModell)_t.Haupt.Inhalt!;

        await m.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.True(m.PdfGespeichert);
        await m.SpeicherePdfCommand.ExecuteAsync(null);

        Assert.Null(dialoge.Vorschlag);
        Assert.Equal(["Protokoll_Haus-Beispiel_2026-06-15.pdf", "Protokoll_Haus-Beispiel_2026-06-15_2.pdf"],
            Directory.GetFiles(ordner).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.EndsWith("_2.pdf", m.PdfOrt);

        // Einmal auf den Stick: Dann kommt das Dateifenster.
        dialoge.Pdf = Path.Combine(_t.Ordner, "stick.pdf");
        await m.SpeicherePdfCommand.ExecuteAsync("woanders");
        Assert.True(File.Exists(dialoge.Pdf));
        Assert.NotNull(dialoge.Vorschlag);
    }

    [Fact]
    public async Task Fehlt_der_Ordner_fragt_die_App_nach_dem_Ort()
    {
        _t.Haupt.SpeichereLaptop(l => l with { PdfOrdner = Path.Combine(_t.Ordner, "weg"), Namensform = Dateinamenform.Datum });
        var dialoge = new Testdialoge { Pdf = Path.Combine(_t.Ordner, "neu.pdf") };
        _t.Haupt.Dialoge = dialoge;
        _t.Haupt.OeffneAnlage(_t.Lege(art: Anlagenart.Bestand).Id, ReiterId.Pruefung);

        await ((PruefungModell)_t.Haupt.Inhalt!).BerichtCommand.ExecuteAsync(null);

        Assert.Equal("2026-06-15_Haus-Beispiel_Pruefbericht.pdf", dialoge.Vorschlag);
        Assert.Contains("nicht erreichbar", dialoge.Titel);
        Assert.True(File.Exists(dialoge.Pdf));
        Assert.Contains("nicht erreichbar", Oeffne().Ordnerhinweis);
    }

    [Fact]
    public async Task Ordner_vergessen_und_Beispielname()
    {
        _t.Haupt.Dialoge = new Testdialoge { Ordner = _t.Ordner };
        var m = Oeffne();
        await m.OrdnerWaehlenCommand.ExecuteAsync(null);
        Assert.Equal(_t.Ordner, _t.Haupt.PdfOrdner);

        m.OrdnerVergessenCommand.Execute(null);
        Waehle(m.Namensformen, "Kunde zuerst");

        Assert.Null(_t.Haupt.PdfOrdner);
        Assert.Equal("Familie-Beispiel_Haus-Beispiel_Protokoll_2026-06-15.pdf", m.Beispielname);
        Assert.Equal(Dateinamenform.Kunde, _t.Haupt.Laptop.Namensform);
    }

    [Fact]
    public void Kunde_steht_im_Dateinamen()
    {
        _t.Haupt.SpeichereLaptop(l => l with { Namensform = Dateinamenform.Kunde });
        var anlage = _t.Lege(kunde: _t.LegeKunde("Hof Vorlage"));

        Assert.Equal("Hof-Vorlage_Haus-Beispiel_Protokoll_2026-06-15.pdf",
            ProtokollErsteller.Dateiname(Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id)));
    }
}
