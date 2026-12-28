using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SkiaSharp;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

// Kunden auf der Startseite, die Kundenseite und «Neue Anlage».
public sealed class KundenTests : IDisposable
{
    private readonly Testumgebung _t = new(uhr: new Testuhr());

    public void Dispose() => _t.Dispose();

    private HauptModell Haupt => _t.Haupt;

    private StartModell Start()
    {
        Haupt.OeffneBereich(BereichId.Anlagen);
        return Assert.IsType<StartModell>(Haupt.Inhalt);
    }

    private KundeModell Seite(Kunde kunde)
    {
        Haupt.OeffneKunde(kunde.Id);
        return Assert.IsType<KundeModell>(Haupt.Inhalt);
    }

    private NeueAnlageModell Neu(Kunde? fuer = null, bool bestand = false)
    {
        if (bestand)
        {
            Haupt.BestehendePruefen();
        }
        else
        {
            Haupt.NeueAnlageFuer(fuer);
        }

        return Assert.IsType<NeueAnlageModell>(Haupt.Inhalt);
    }

    private Kunde? KundeVon(Guid anlage) => Haupt.Dienste.Kunden.Zuordnung().TryGetValue(anlage, out var id)
        ? Haupt.Dienste.Kunden.Alle().Single(k => k.Id == id) : null;

    // ---- Startseite ----

    [Fact]
    public void Start_ordnet_die_Anlagen_nach_Kunden()
    {
        var beispiel = _t.LegeKunde();
        _t.LegeKunde("Muster Holzbau", "");
        _t.Lege(kunde: beispiel, erledigt: 5);
        _t.Lege(name: "Ferienhaus Beispiel", ort: "Flums", kunde: beispiel);
        _t.Lege(name: "Haus Bestand", art: Anlagenart.Bestand);

        var gruppen = Start().Gruppen;

        Assert.Equal(["Familie Beispiel", "Muster Holzbau", "Noch ohne Kunde"], gruppen.Select(g => g.Name));
        Assert.Equal("Musterweg 1, 8706 Meilen, 2 Anlagen", gruppen[0].Zeile);
        Assert.Equal("Keine Anlage", gruppen[1].Zeile);
        Assert.Equal(["Ferienhaus Beispiel", "Haus Beispiel"], gruppen[0].Anlagen.Select(a => a.Zeile.Name));
        Assert.Equal([false, false, true], gruppen.Select(g => g.OhneKunde));
        Assert.Equal("Haus Bestand", Assert.Single(gruppen[2].Anlagen).Zeile.Name);
        Assert.Equal("Familie Beispiel, Haus Beispiel, Schritt 6 von 11", Start().LaufendeZeile);
    }

    [Theory]
    [InlineData("holzbau", "Werkstatt Muster")]
    [InlineData("FLUMS", "Werkstatt Muster")]
    [InlineData("test-7", "Haus Beispiel")]
    [InlineData("musterweg", "Haus Beispiel")]
    [InlineData("haus beispiel meilen", "Haus Beispiel")]
    [InlineData("gibt es nicht", null)]
    public void Suche_findet_Kunde_Ort_Adresse_und_Seriennummer(string suche, string? erwartet)
    {
        var haus = _t.Lege(kunde: _t.LegeKunde());
        _t.Speicher.Speichere(haus with { Seriennummer = "TEST-700" });
        _t.Lege(name: "Werkstatt Muster", ort: "Flums", kunde: _t.LegeKunde("Muster Holzbau", ""));
        var start = Start();

        start.Suche = suche;

        Assert.Equal(erwartet is null ? [] : [erwartet],
            start.Gruppen.SelectMany(g => g.Anlagen).Select(a => a.Zeile.Name));
        Assert.Equal(erwartet is null, start.NichtsGefunden);
        start.AlleZeigenCommand.Execute(null);
        Assert.Equal(2, start.Gruppen.Count);
        Assert.Equal("", start.Suche);
    }

    [Fact]
    public void Ein_Kunde_ohne_Anlage_laesst_sich_finden()
    {
        _t.LegeKunde();
        var start = Start();

        start.Suche = "familie";
        Assert.Single(start.Gruppen);
        start.Suche = "000 00 01";
        Assert.Single(start.Gruppen);
        start.Suche = "holz";
        Assert.Empty(start.Gruppen);
    }

    [Fact]
    public void Filter_zaehlen_und_waehlen_nach_Stand()
    {
        _t.Lege(erledigt: 5);
        _t.Lege(name: "Stall", erledigt: 11, kunde: _t.LegeKunde("Hof Vorlage", ""));
        _t.Lege(name: "Haus Bestand", art: Anlagenart.Bestand);
        _t.LegeKunde();
        var start = Start();

        Assert.Equal(["Alle 3", "In Arbeit 1", "Prüfung offen 1", "Fertig 1"], start.Filter.Select(f => f.Text));

        start.Filter[3].Gewaehlt = true;
        Assert.Equal(["Hof Vorlage"], start.Gruppen.Select(g => g.Name));
        start.Filter[2].Gewaehlt = true;
        Assert.Equal("Haus Bestand", Assert.Single(Assert.Single(start.Gruppen).Anlagen).Zeile.Name);
    }

    [Fact]
    public void Eine_Anlage_laesst_sich_einem_Kunden_zuordnen()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege();
        var zuordnung = Assert.Single(Start().Gruppen.Single(g => g.OhneKunde).Anlagen).Zuordnung;

        zuordnung.UmschaltenCommand.Execute(null);
        Assert.True(zuordnung.IstOffen);
        Assert.False(zuordnung.ZuordnenCommand.CanExecute(null));
        zuordnung.Kunde = kunde;
        zuordnung.ZuordnenCommand.Execute(null);

        Assert.Equal(kunde, KundeVon(anlage.Id));
        Assert.DoesNotContain(Assert.IsType<StartModell>(Haupt.Inhalt).Gruppen, g => g.OhneKunde);
        Assert.Equal("«Haus Beispiel» gehört jetzt zu Familie Beispiel.", Haupt.Meldung);
    }

    [Fact]
    public void Aus_einer_Anlage_wird_ein_neuer_Kunde()
    {
        var anlage = _t.Lege();

        Start().Gruppen[0].Anlagen[0].Zuordnung.NeuerKundeCommand.Execute(null);

        var seite = Assert.IsType<KundeModell>(Haupt.Inhalt);
        Assert.True(seite.Bearbeitet);
        Assert.Equal("Haus Beispiel", KundeVon(anlage.Id)!.Name);
        Assert.Single(seite.Anlagen);
    }

    // Die Auswahl ohne Kunde zeichnete sonst die ganze Startseite in das Feld.
    [Fact]
    public void Keine_Seite_gilt_fuer_eine_leere_Auswahl() =>
        Assert.DoesNotContain(_t.Register.Vorlagen, v => v.Match(null));

    // ---- Kundenseite ----

    [Fact]
    public void Neuer_Kunde_entsteht_erst_mit_einem_Namen()
    {
        Haupt.NeuerKunde();
        var seite = Assert.IsType<KundeModell>(Haupt.Inhalt);
        Assert.True(seite.Bearbeitet);
        Assert.False(seite.IstGespeichert);
        seite.Telefon = "000 000 00 01";
        Haupt.UebernimmEingaben();
        Assert.Empty(Haupt.Dienste.Kunden.Alle());
        Assert.NotNull(seite.Ungespeichert);

        seite.Name = " Familie Beispiel ";
        Haupt.UebernimmEingaben();

        Assert.True(seite.IstGespeichert);
        Assert.Null(seite.Ungespeichert);
        var kunde = Assert.Single(Haupt.Dienste.Kunden.Alle());
        Assert.Equal(("Familie Beispiel", "000 000 00 01"), (kunde.Name, kunde.Telefon));
    }

    [Fact]
    public void Leere_Seite_eines_neuen_Kunden_laesst_sich_ohne_Frage_verlassen()
    {
        Haupt.NeuerKunde();
        Haupt.OeffneBereich(BereichId.Anlagen);

        Assert.Null(Haupt.Rueckfrage);
        Assert.IsType<StartModell>(Haupt.Inhalt);
        Assert.Empty(Haupt.Dienste.Kunden.Alle());
    }

    [Fact]
    public void Ohne_Namen_bleibt_der_alte_gespeichert()
    {
        var kunde = _t.LegeKunde();
        var seite = Seite(kunde);
        seite.BearbeitenCommand.Execute(null);
        seite.Name = " ";
        seite.Notiz = "Neue Notiz";

        seite.BearbeitenCommand.Execute(null);

        Assert.True(seite.Bearbeitet);
        Assert.NotNull(seite.NameFehler);
        Assert.Contains("bleibt «Familie Beispiel»", seite.Ungespeichert);
        Assert.Equal(kunde with { Notiz = "Neue Notiz" }, Haupt.Dienste.Kunden.Alle().Single());
        Assert.Equal("Familie Beispiel", seite.Titel);
    }

    [Fact]
    public void Kontakt_zeigt_nur_was_eingetragen_ist()
    {
        var seite = Seite(_t.LegeKunde());

        Assert.Equal(["Adresse", "Telefon"], seite.Kontakt.Select(k => k.Name));
    }

    [Fact]
    public void Kunde_loeschen_fragt_und_nimmt_alles_mit()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var foto = Haupt.Dienste.Fotos.Importiere(anlage.Id, "netzcode",
            Testbild.Schreibe(_t.Ordner, "foto.jpg", SKColors.SteelBlue));
        var andere = _t.Lege(name: "Haus Bestand");

        Seite(kunde).LoescheCommand.Execute(null);
        Assert.Contains("1 Anlage", Haupt.Rueckfrage!.Text);
        Assert.Contains("Erinnerungen", Haupt.Rueckfrage.Text);
        Assert.Single(Haupt.Dienste.Kunden.Alle());
        Haupt.Rueckfrage.Ja.Execute(null);

        Assert.Empty(Haupt.Dienste.Kunden.Alle());
        Assert.Equal(andere.Id, Assert.Single(_t.Speicher.Alle()).Id);
        Assert.False(File.Exists(Haupt.Dienste.Fotos.Pfad(foto)));
        Assert.IsType<StartModell>(Haupt.Inhalt);
    }

    [Theory]
    [InlineData(0, Anlagenart.Neu, "Starten", ReiterId.Einrichtung)]
    [InlineData(5, Anlagenart.Neu, "Fortsetzen", ReiterId.Einrichtung)]
    [InlineData(11, Anlagenart.Neu, "Öffnen", ReiterId.Anlage)]
    [InlineData(0, Anlagenart.Bestand, "Zur Prüfung", ReiterId.Pruefung)]
    public void Die_Anlage_fuehrt_gleich_weiter(int erledigt, Anlagenart art, string text, string reiter)
    {
        var kunde = _t.LegeKunde();
        _t.Lege(kunde: kunde, erledigt: erledigt, art: art);
        var karte = Assert.Single(Seite(kunde).Anlagen);

        Assert.Equal(text, karte.WeiterText);
        karte.WeiterCommand.Execute(null);

        Assert.Equal(reiter, Haupt.Reiter.Single(r => r.IstAktiv).Id);
        Assert.Equal(kunde, Haupt.GewaehlterKunde);
        Haupt.OeffneGewaehltenKundenCommand.Execute(null);
        Assert.IsType<KundeModell>(Haupt.Inhalt);
    }

    [Fact]
    public void Besuch_notieren()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var seite = Seite(kunde);
        seite.BesuchNotierenCommand.Execute(null);
        Assert.Equal("15.06.2026", seite.BesuchDatum);
        seite.BesuchDatum = "31.02.2026";
        seite.BesuchText = "Netzladung kontrolliert";
        Assert.NotNull(seite.Ungespeichert);

        seite.BesuchSpeichernCommand.Execute(null);
        Assert.NotNull(seite.BesuchFehler);
        Assert.Empty(Haupt.Dienste.Verlauf.Alle());

        seite.BesuchDatum = "14.5.2026";
        seite.BesuchSpeichernCommand.Execute(null);

        var eintrag = Assert.Single(seite.Verlauf);
        Assert.Equal(("14.05.2026", "Besuch", "Haus Beispiel", "Netzladung kontrolliert"),
            (eintrag.Datum, eintrag.Titel, eintrag.Anlage, eintrag.Text));
        Assert.False(seite.NotiertBesuch);
        Assert.Null(seite.Ungespeichert);
        Assert.Equal(anlage.Id, Haupt.Dienste.Verlauf.Alle().Single().AnlageId);

        eintrag.Loesche!.Execute(null);
        Haupt.Rueckfrage!.Ja.Execute(null);
        Assert.Empty(seite.Verlauf);
    }

    [Fact]
    public void Ein_Besuch_braucht_einen_Text()
    {
        var seite = Seite(_t.LegeKunde());
        seite.BesuchNotierenCommand.Execute(null);

        seite.BesuchSpeichernCommand.Execute(null);

        Assert.NotNull(seite.BesuchFehler);
        Assert.Empty(Haupt.Dienste.Verlauf.Alle());
    }

    [Fact]
    public void Der_Verlauf_sammelt_Einrichtung_Protokolle_und_Fotos()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde, erledigt: 5);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "batterie.ladestrom", "40", Haupt.Dienste.Jetzt,
            Herkunft.Abgetippt));
        var bild = Testbild.Schreibe(_t.Ordner, "foto.jpg", SKColors.SteelBlue);
        Haupt.Dienste.Fotos.Importiere(anlage.Id, "netzcode", bild);
        Haupt.Dienste.Fotos.Importiere(anlage.Id, "typenschild-batterie", bild);
        Haupt.Dienste.Verlauf.SpeichereProtokoll(new Verlaufseintrag(Guid.NewGuid(), null, anlage.Id,
            Verlaufsart.Pruefbericht, Haupt.Dienste.Jetzt.AddDays(1), "Alles in Ordnung.", "p.pdf"), [1]);

        var seite = Seite(kunde);

        Assert.Equal(["Prüfbericht", "Einrichtung läuft", "2 Fotos"], seite.Verlauf.Select(e => e.Titel));
        Assert.Equal("5 von 11 Schritten", seite.Verlauf[1].Text);
        Assert.Equal("Typenschild Batterie", seite.Verlauf[2].Fotos[1].Name);
        seite.Arten[1].OeffneCommand.Execute(null);
        Assert.Equal(["Prüfbericht"], seite.Verlauf.Select(e => e.Titel));
        seite.Arten[2].OeffneCommand.Execute(null);
        Assert.Equal(["2 Fotos"], seite.Verlauf.Select(e => e.Titel));
    }

    [AvaloniaFact]
    public async Task Ein_gespeichertes_Protokoll_steht_im_Verlauf_und_laesst_sich_oeffnen()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde, erledigt: 5);
        var dialoge = new Testdialoge { Pdf = Path.Combine(_t.Ordner, "protokoll.pdf") };
        Haupt.Dialoge = dialoge;
        Haupt.OeffneAnlage(anlage.Id, ReiterId.Protokoll);
        var abschluss = Assert.IsType<AbschlussModell>(Haupt.Inhalt);

        await abschluss.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.Null(abschluss.PdfFehler);
        // Auch wenn die weitergegebene Datei längst weg ist.
        var original = File.ReadAllBytes(dialoge.Pdf);
        File.Delete(dialoge.Pdf);

        var eintrag = Assert.Single(Seite(kunde).Verlauf);
        Assert.Equal(("Einstellprotokoll", "5 von 11 Schritten eingestellt."), (eintrag.Titel, eintrag.Text));
        await eintrag.OeffnePdf!.ExecuteAsync(null);

        Assert.Equal(original, File.ReadAllBytes(dialoge.Geoeffnet!));
        Assert.StartsWith(_t.Ordner, dialoge.Geoeffnet);
        _t.StarteNeu();
        Assert.False(File.Exists(dialoge.Geoeffnet));
    }

    [AvaloniaFact]
    public async Task Ein_Pruefbericht_steht_im_Verlauf()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde, art: Anlagenart.Bestand);
        Haupt.Dialoge = new Testdialoge { Pdf = Path.Combine(_t.Ordner, "bericht.pdf") };
        Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);

        await Assert.IsType<PruefungModell>(Haupt.Inhalt).BerichtCommand.ExecuteAsync(null);

        var eintrag = Assert.Single(Haupt.Dienste.Verlauf.Kunde(kunde.Id));
        Assert.Equal(Verlaufsart.Pruefbericht, eintrag.Art);
        Assert.Matches("^Keine Vorschläge, [0-9]+ Werte nicht geprüft\\.$", eintrag.Text);
    }

    [AvaloniaFact]
    public async Task Ein_Protokoll_laesst_sich_samt_geoeffneter_Kopie_loeschen()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var seite = await MitGeoeffnetemPdf(kunde, anlage);
        var dialoge = (Testdialoge)Haupt.Dialoge!;
        Assert.True(File.Exists(dialoge.Geoeffnet));

        seite.Verlauf[0].Loesche!.Execute(null);
        Assert.Contains("PDF", Haupt.Rueckfrage!.Text);
        Haupt.Rueckfrage.Ja.Execute(null);

        Assert.Empty(seite.Verlauf);
        Assert.Null(seite.Verlaufsfehler);
        Assert.False(File.Exists(dialoge.Geoeffnet));
        Assert.Single(_t.Speicher.Alle());
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Geoeffnete_PDF_verschwinden_mit_Kunde_oder_Anlage(bool ganzerKunde)
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var seite = await MitGeoeffnetemPdf(kunde, anlage);

        if (ganzerKunde)
        {
            seite.LoescheCommand.Execute(null);
        }
        else
        {
            Haupt.FrageLoeschen(_t.Oeffne(anlage));
            Assert.Contains("älteren Backups", Haupt.Rueckfrage!.Text);
        }

        Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.False(File.Exists(((Testdialoge)Haupt.Dialoge!).Geoeffnet));
    }

    private async Task<KundeModell> MitGeoeffnetemPdf(Kunde kunde, Anlage anlage)
    {
        Haupt.Dienste.Verlauf.SpeichereProtokoll(new Verlaufseintrag(Guid.NewGuid(), null, anlage.Id,
            Verlaufsart.Pruefbericht, Haupt.Dienste.Jetzt, "", "bericht.pdf"), [1]);
        Haupt.Dialoge = new Testdialoge();
        var seite = Seite(kunde);
        await seite.Verlauf[0].OeffnePdf!.ExecuteAsync(null);
        return seite;
    }

    // Der Name könnte aus einem fremden Backup kommen. Windows startet nach der Endung.
    [Theory]
    [InlineData("Protokoll_Haus-Süd 1.pdf", "Protokoll_Haus-Süd 1.pdf")]
    [InlineData("boese.bat", "boese.bat.pdf")]
    [InlineData("../boese.bat:x.pdf", ".._boese.bat_x.pdf")]
    [InlineData("", ".pdf")]
    public void Geoeffnet_wird_immer_ein_PDF(string name, string erwartet) =>
        Assert.Equal(erwartet, Pdfansicht.Name(name));

    // Zuerst die Datenbank: Scheitert sie, darf kein Foto fehlen.
    [Fact]
    public void Scheitert_das_Loeschen_sind_alle_Fotos_noch_da()
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege(kunde: kunde);
        var foto = Haupt.Dienste.Fotos.Importiere(anlage.Id, "netzcode",
            Testbild.Schreibe(_t.Ordner, "foto.jpg", SKColors.SteelBlue));
        using (var verbindung = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_t.Pfad};Pooling=False"))
        {
            verbindung.Open();
            using var befehl = verbindung.CreateCommand();
            befehl.CommandText = "CREATE TRIGGER halt BEFORE DELETE ON kunden BEGIN SELECT RAISE(ABORT, 'Testfehler'); END";
            befehl.ExecuteNonQuery();
        }

        Seite(kunde).LoescheCommand.Execute(null);
        Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Contains("Testfehler", Haupt.Meldung);
        Assert.True(File.Exists(Haupt.Dienste.Fotos.Pfad(foto)));
        Assert.Single(Haupt.Dienste.Fotos.Fotos(anlage.Id));
    }

    [Fact]
    public void Gleiche_Namen_unterscheidet_die_Adresse()
    {
        _t.LegeKunde();
        var zweite = _t.LegeKunde("Familie Beispiel", "");

        var neu = Neu();

        Assert.Equal(["", "Musterweg 1, 8706 Meilen", zweite.Telefon],
            neu.Kunden.Select(k => k.Zusatz).OrderBy(z => z.Length == 0 ? 0 : z == zweite.Telefon ? 2 : 1));
    }

    [AvaloniaFact]
    public void Nur_eine_Einrichtung_zeigt_Schritte()
    {
        var kunde = _t.LegeKunde();
        _t.Lege(kunde: kunde, erledigt: 5);
        _t.Lege(name: "Haus Bestand", kunde: kunde, art: Anlagenart.Bestand);
        Seite(kunde);

        var fenster = _t.Zeige();

        Assert.Single(fenster.Sichtbar<WrAssistent.App.Ansichten.Fortschrittszellen>());
    }

    // ---- Neue Anlage ----

    [Fact]
    public void Aehnliche_Anlage_uebernimmt_nur_die_Eckdaten()
    {
        var kunde = _t.LegeKunde();
        var vorlage = _t.Lege(Testumgebung.Zwoelf with { WeitererWechselrichter = true }, "Stall", kunde: kunde, erledigt: 11);
        vorlage = vorlage with { Geraetetyp = "SUN-X", Seriennummer = "TEST-1", Firmware = "1.0", Batterietyp = "Akku" };
        _t.Speicher.Speichere(vorlage);
        _t.Speicher.SetzeBemerkung(vorlage.Id, "Bemerkung");
        _t.Speicher.SpeichereIstwert(new Istwert(vorlage.Id, "batterie.ladestrom", "40", Haupt.Dienste.Jetzt, Herkunft.Abgetippt));
        _t.Speicher.SpeichereVerbindung(new Verbindungsdaten(vorlage.Id, "192.0.2.7", null, null, null, null, null));
        Haupt.Dienste.Fotos.Importiere(vorlage.Id, "netzcode", Testbild.Schreibe(_t.Ordner, "foto.jpg", SKColors.SteelBlue));
        var neu = Neu(kunde);
        Assert.Equal(kunde.Id, neu.Kunde!.Id);
        neu.Name = "Wohnhaus";
        neu.Ort = "Hinwil";
        neu.Vorlagen.Single(v => v.Titel == "Wie «Stall»").Gewaehlt = true;
        Assert.Equal("Das kommt von «Stall»", neu.VorlagenTitel);
        Assert.Contains(neu.Uebernommen, z => z is { Name: "Weiterer Wechselrichter", Wert: "ja", Pruefen: false });
        Assert.Contains(neu.Uebernommen, z => z is { Name: "Solarmodule", Wert: "9600 Wp", Pruefen: true });

        neu.AnlegenCommand.Execute(null);

        var id = Haupt.Gewaehlt!.Id;
        var anlage = _t.Speicher.Alle().Single(a => a.Id == id);
        Assert.Equal(new Anlage(id, "Wohnhaus", "Hinwil", Anlagenart.Neu, vorlage.Eckdaten, "", "", "", anlage.Geaendert), anlage);
        Assert.Empty(_t.Speicher.Schritte(id));
        Assert.Empty(_t.Speicher.Istwerte(id));
        Assert.Empty(Haupt.Dienste.Fotos.Fotos(id));
        Assert.Null(_t.Speicher.Verbindung(id));
        Assert.Equal("", _t.Speicher.Bemerkung(id));
        Assert.Equal(kunde, KundeVon(id));
        Assert.Contains("Solarmodule und cos φ", Haupt.Meldung);
    }

    [Fact]
    public void Leer_beginnen_ist_vorgewaehlt()
    {
        var kunde = _t.LegeKunde();
        _t.Lege(kunde: kunde);
        var neu = Neu(kunde);

        Assert.True(neu.Vorlagen[0].Gewaehlt);
        Assert.True(neu.BeginntLeer);
        neu.AnlegenCommand.Execute(null);

        var anlage = _t.Speicher.Alle().Single(a => a.Name == "Neue Anlage");
        Assert.Equal(Auswahl.Leer, anlage.Eckdaten);
        Assert.Null(Haupt.Meldung);
    }

    // Eine Vorauswahl, die niemand bemerkt, brächte die Anlage zum falschen Kunden.
    [Fact]
    public void Ohne_Kunde_wird_nichts_angelegt()
    {
        _t.LegeKunde();
        var neu = Neu();
        Assert.Null(neu.Kunde);

        neu.AnlegenCommand.Execute(null);
        Assert.NotNull(neu.Kundenfehler);
        neu.Kunde = neu.Kunden.Single(k => k.Id is null);
        Assert.True(neu.IstNeuerKunde);
        neu.AnlegenCommand.Execute(null);
        Assert.NotNull(neu.Kundenfehler);
        Assert.Empty(_t.Speicher.Alle());

        neu.NeuerName = "Hof Vorlage";
        neu.AnlegenCommand.Execute(null);

        Assert.Equal("Hof Vorlage", KundeVon(Haupt.Gewaehlt!.Id)!.Name);
        Assert.Equal(2, Haupt.Dienste.Kunden.Alle().Count);
    }

    [Fact]
    public void Bestehende_Anlage_pruefen()
    {
        var neu = Neu(bestand: true);
        Assert.Equal("Bestehende Anlage prüfen", neu.Titel);
        // Ohne Kunden gibt es nur eine Möglichkeit.
        Assert.True(neu.IstNeuerKunde);
        neu.NeuerName = "Familie Beispiel";

        neu.AnlegenCommand.Execute(null);

        Assert.Equal(("Bestehende Anlage", Anlagenart.Bestand), (Haupt.Gewaehlt!.Name, Haupt.Gewaehlt.Art));
    }

    [Fact]
    public void Vorlagen_vom_selben_Kunden_kommen_zuerst_und_nur_mit_ganzen_Eckdaten()
    {
        var kunde = _t.LegeKunde();
        var hof = _t.LegeKunde("Hof Vorlage", "");
        foreach (var name in new[] { "A", "B", "C" })
        {
            _t.Lege(name: name, kunde: hof);
        }

        _t.Lege(Auswahl.Leer, "Unfertig", kunde: kunde);
        _t.Lege(Testumgebung.Zwoelf with { ModellId = AnlageModell.AnderesModell }, "Unbekannt", kunde: kunde);
        _t.Lege(name: "Z", kunde: kunde);
        var neu = Neu(kunde);

        Assert.Equal(["Leer beginnen", "Wie «Z»"], neu.Vorlagen.Take(2).Select(v => v.Titel));
        Assert.Equal(4, neu.Vorlagen.Count);
        neu.WeitereVorlagenCommand.Execute(null);
        Assert.Equal(5, neu.Vorlagen.Count);
        Assert.False(neu.HatWeitereVorlagen);
    }

    [Fact]
    public void Abbrechen_fragt_nicht_die_Navigation_schon()
    {
        var neu = Neu(_t.LegeKunde());
        neu.Name = "Halb getippt";
        Haupt.OeffneBereich(BereichId.Backup);
        Assert.NotNull(Haupt.Rueckfrage);
        Haupt.Rueckfrage.Nein.Execute(null);

        neu.AbbrechenCommand.Execute(null);

        Assert.Null(Haupt.Rueckfrage);
        Assert.IsType<KundeModell>(Haupt.Inhalt);
        Assert.Empty(_t.Speicher.Alle());
    }

    // ---- Backup ----

    [Theory]
    [InlineData("kunde")]
    [InlineData("zuordnung")]
    [InlineData("besuch")]
    [InlineData("erinnerung")]
    [InlineData("erledigt")]
    [InlineData("kontrolle")]
    [InlineData("freigabe")]
    [InlineData("firmware")]
    [InlineData("cloud")]
    public async Task Aenderungen_an_Kunden_gelten_als_nicht_gesichert(string was)
    {
        var kunde = _t.LegeKunde();
        var anlage = _t.Lege();
        var alte = Haupt.Dienste.Erinnerungen.Merke(kunde.Id, new DateOnly(2030, 1, 1), "Anrufen");
        var backup = Haupt.Backup;
        backup.MerkePasswort("langes Testpasswort");
        backup.SetzeZielordner(Directory.CreateDirectory(Path.Combine(_t.Ordner, "ziel")).FullName);
        await backup.Sichere();
        await Bis(() => backup.Daten == Datenlage.Aktuell);

        switch (was)
        {
            case "kunde":
                Haupt.Dienste.Kunden.Speichere(kunde with { Notiz = "neu" });
                break;
            case "zuordnung":
                Haupt.Dienste.Kunden.OrdneZu(anlage.Id, kunde.Id);
                break;
            case "erinnerung":
                Haupt.Dienste.Erinnerungen.Merke(kunde.Id, new DateOnly(2030, 1, 2), "Nochmals anrufen");
                break;
            case "erledigt":
                Haupt.Dienste.Erinnerungen.Erledige(alte.Id, Haupt.Dienste.Jetzt);
                break;
            case "kontrolle":
                Haupt.Dienste.Kontrollen.Merke(new Kontrolle(Guid.NewGuid(), anlage.Id, Haupt.Dienste.Jetzt, "{}"));
                break;
            case "freigabe":
                Haupt.Dienste.Firmware.Speichere(
                    new Firmwarefreigabe("lv-12", "", "2005-1130-0000", "", "Test", Haupt.Dienste.Jetzt));
                break;
            case "firmware":
                Haupt.Dienste.Firmware.Merke(Stand(anlage, Haupt.Dienste.Jetzt));
                break;
            case "cloud":
                Haupt.Dienste.CloudAnlagen.Uebernimm([new Clouduebernahme(new Cloudnummer("Deye", 5), anlage.Id)]);
                break;
            default:
                Haupt.Dienste.Verlauf.NotiereBesuch(kunde.Id, null, Haupt.Dienste.Jetzt, "Vor Ort");
                break;
        }

        backup.VergleicheDaten();
        await Bis(() => backup.Daten == Datenlage.Geaendert);
    }

    // Sonst gälte nach jedem Blick in die Geräteinfo alles als nicht gesichert.
    [Fact]
    public async Task Dieselbe_Firmware_nochmals_gelesen_ist_keine_Aenderung()
    {
        var anlage = _t.Lege();
        Haupt.Dienste.Firmware.Merke(Stand(anlage, Haupt.Dienste.Jetzt));
        var backup = Haupt.Backup;
        backup.MerkePasswort("langes Testpasswort");
        backup.SetzeZielordner(Directory.CreateDirectory(Path.Combine(_t.Ordner, "ziel")).FullName);
        await backup.Sichere();
        await Bis(() => backup.Daten == Datenlage.Aktuell);

        Haupt.Dienste.Firmware.Merke(Stand(anlage, Haupt.Dienste.Jetzt.AddHours(1)));
        backup.VergleicheDaten();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        Assert.Equal(Datenlage.Aktuell, backup.Daten);
    }

    private static Firmwarestand Stand(Anlage anlage, DateTimeOffset zeit) =>
        new(anlage.Id, "lv-12", "TEST000001", "2005-1128-0000", "1001-C047", zeit);

    private static async Task Bis(Func<bool> erreicht)
    {
        for (var i = 0; i < 500 && !erreicht(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(erreicht());
    }

    // ---- Mit Fenster ----

    [AvaloniaFact]
    public void Suchen_und_Oeffnen_im_Fenster()
    {
        var kunde = _t.LegeKunde();
        _t.Lege(kunde: kunde);
        _t.StarteNeu();
        var fenster = _t.Zeige();

        fenster.Finde<TextBox>("Suche").Text = "gibt es nicht";
        Testumgebung.Ruhe();
        Assert.Contains("Nichts gefunden", fenster.Texte());
        fenster.Knopf("Alle zeigen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Haus Beispiel", fenster.Texte());

        Haupt.OeffneKunde(kunde.Id);
        Testumgebung.Ruhe();
        Assert.Contains("Kontakt", fenster.Texte());
        fenster.Knopf("Neue Anlage für diesen Kunden").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Womit beginnen?", fenster.Texte());
    }
}
