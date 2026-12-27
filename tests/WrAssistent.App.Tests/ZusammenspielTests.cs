using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;
using PdfPigDokument = UglyToad.PdfPig.PdfDocument;

namespace WrAssistent.App.Tests;

// Wo Einrichtung, Prüfung, Protokoll und Auslesen dieselben Daten benutzen.
public sealed class ZusammenspielTests : IDisposable
{
    private static readonly Eckdaten Zwoelf = Testumgebung.Zwoelf;

    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    public static TheoryData<string> Modelle => [.. new DeyeModul().Modelle.Select(m => m.Id)];

    [Fact]
    public void Reihenfolge_der_Reiter()
    {
        _t.Oeffne(_t.Lege());
        // «Werte schreiben» gibt es nur in der getrennten Testversion.
        string[] schreiben = Anwendung.KannSchreiben ? ["Werte schreiben"] : [];
        Assert.Equal(["Anlage", "Einrichtung", "Prüfung", "Protokoll", "Gerät auslesen", "Geräteinfo", "Kontrolle", "Live", .. schreiben],
            _t.Haupt.Reiter.Select(r => r.Name));

        _t.Oeffne(_t.Lege(art: Anlagenart.Bestand));
        Assert.Equal(["Anlage", "Prüfung", "Gerät auslesen", "Geräteinfo", "Kontrolle", "Live", .. schreiben],
            _t.Haupt.Reiter.Select(r => r.Name));
    }

    [Theory]
    [MemberData(nameof(Modelle))]
    public void Jede_Regel_hat_Name_und_Eingabe(string modellId)
    {
        var modul = new DeyeModul();
        var art = modul.Modelle.First(m => m.Id == modellId).Art;
        var anlage = _t.Lege(new Eckdaten(modellId, modul.Batterien.First(b => b.Art == art).Id, 4, 9600, 0.92m, true, true),
            art: Anlagenart.Bestand);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        var m = Assert.IsType<PruefungModell>(_t.Haupt.Inhalt);

        // Der Strom der Inbetriebnahme ist an einer bestehenden Anlage überholt, er wird nicht geprüft.
        var regeln = modul.Berechne(anlage.Eckdaten).Werte.Select(w => w.Id)
            .Where(id => id != "netzladung.strom.inbetriebnahme").ToList();
        Assert.Contains("nutzungszeiten.aktiv", regeln);
        Assert.All(regeln, id =>
        {
            var feld = Assert.Single(m.Felder, f => f.Ziel.Id == id);
            Assert.NotEqual(id, feld.Name);
            Assert.Contains(feld, m.Wichtigste.Concat(m.Gruppen.SelectMany(g => g.Felder)));
        });
        Assert.Equal(m.Felder.Count, m.Felder.Select(f => f.Name).Distinct().Count());

        var luecken = string.Join(", ", m.Luecken.Select(l => l.Text));
        Assert.Contains("Micro Inv Input", luecken);
        Assert.Contains("Betrieb mit Generator", luecken);
        Assert.All(m.NichtGeprueft, id => Assert.DoesNotContain(id, luecken.Split(", ")));
    }

    [Fact]
    public void Pruefbericht_nennt_jeden_Wert_beim_Namen()
    {
        var anlage = _t.Lege(Zwoelf with { WeitererWechselrichter = true, Generator = true }, art: Anlagenart.Bestand);
        var ziel = Path.Combine(_t.Ordner, "bericht.pdf");
        var satz = Auswahl.Berechne(_t.Haupt.Dienste.Modul, anlage.Eckdaten);
        Protokollablage.Schreibe(Protokollablage.Pruefung(_t.Haupt.Dienste, anlage, satz,
            Pruefstand.Lies(_t.Haupt.Dienste, anlage)!), ziel);

        using var pdf = PdfPigDokument.Open(File.ReadAllBytes(ziel));
        var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
        Assert.DoesNotContain("Weiterer Wert", text);
        Assert.Contains("Betrieb mit Generator", text);
        Assert.Contains("Nutzungszeiten", text);
    }

    // Die Begründung aus der Einrichtung gilt auch in der Prüfung und geht durch das Öffnen nicht verloren.
    [Fact]
    public void Begruendung_der_Einrichtung_gilt_in_Pruefung_und_Protokoll()
    {
        var anlage = _t.Lege(erledigt: 3);
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Einrichtung);
        var e = Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
        var feld = e.Aktuell.Felder.Single(f => f.Name == "Low Batt");
        feld.WeicheAbCommand.Execute(null);
        feld.Eingabe = "15";
        feld.Begruendung = "Wunsch des Kunden";
        e.Bestaetige();

        _t.Haupt.OeffneReiter(ReiterId.Pruefung);
        var karte = Assert.Single(Assert.IsType<PruefungModell>(_t.Haupt.Inhalt).Vorschlaege);
        Assert.Equal((Entscheid.Abgelehnt, "Wunsch des Kunden"), (karte.Entscheid, karte.Begruendung));
        Assert.Equal("Wunsch des Kunden", ImProtokoll(anlage));

        // Ausgelesen steht etwas anderes am Gerät: Die alte Begründung passt nicht mehr dazu.
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "batterie.schwach", "18", _t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
        Assert.Null(ImProtokoll(anlage));
        _t.Haupt.OeffneReiter(ReiterId.Anlage);
        _t.Haupt.OeffneReiter(ReiterId.Einrichtung);
        e = Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
        e.Oeffne("batterie-schwach");
        feld = e.Aktuell.Felder.Single(f => f.Name == "Low Batt");
        Assert.False(feld.Abweichend);
        Assert.Contains("18", feld.Zusatz);
    }

    private string? ImProtokoll(Anlage anlage) =>
        Protokollablage.Einrichtung(_t.Haupt.Dienste, anlage.Id).Entscheidungen.SingleOrDefault()?.Begruendung;

    // Ein Klick auf «Eingestellt» mit neuem Wert nimmt einem Entscheid der Prüfung die Gültigkeit.
    [Fact]
    public void Neuer_Wert_in_der_Einrichtung_loest_den_Entscheid_der_Pruefung_ab()
    {
        var anlage = _t.Lege(erledigt: 3);
        _t.Speicher.SpeichereIstwert(new Istwert(anlage.Id, "batterie.schwach", "20", _t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        Assert.IsType<PruefungModell>(_t.Haupt.Inhalt).Vorschlaege.Single().AnnehmenCommand.Execute(null);

        _t.Haupt.OeffneReiter(ReiterId.Einrichtung);
        Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt).Bestaetige();

        Assert.Equal(Entscheid.Offen, _t.Speicher.Entscheidungen(anlage.Id).Single().Entscheid);
    }

    public static TheoryData<string, string, int> Unvollstaendig => new()
    {
        { "", "", 0 }, { "lv-12", "", 0 }, { "lv-12", "lv-5", 0 }, { "lv-12", "", 4 }, { "", "lv-5", 4 },
        { AnlageModell.AnderesModell, "", 0 },
    };

    [Theory]
    [MemberData(nameof(Unvollstaendig))]
    public void Unvollstaendige_Eckdaten_rechnen_nirgends(string modell, string batterie, int module)
    {
        foreach (var art in new[] { Anlagenart.Neu, Anlagenart.Bestand })
        {
            var anlage = _t.Lege(new Eckdaten(modell, batterie, module, 9600, null, false, false), art.ToString(), art);
            foreach (var reiter in new[]
                     {
                         ReiterId.Anlage, ReiterId.Einrichtung, ReiterId.Pruefung, ReiterId.Protokoll, ReiterId.Auslesen,
                         ReiterId.Geraeteinfo, ReiterId.Live,
                     })
            {
                _t.Haupt.OeffneAnlage(anlage.Id, reiter);
                Assert.Null(_t.Haupt.Meldung);
                Assert.IsNotType<PruefungModell>(_t.Haupt.Inhalt);
            }

            Assert.Null(Auswahl.Pruefe(_t.Haupt.Dienste.Modul, anlage.Eckdaten, new Dictionary<string, string>()));
        }

        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.All(_t.Haupt.Anlagen, z => Assert.DoesNotContain("Geprüft", z.Stand));
    }

    [Fact]
    public void Startseite_zeigt_den_Stand_der_Pruefung()
    {
        var anlage = _t.Lege(art: Anlagenart.Bestand);
        Assert.Equal("Prüfung offen", Stand());

        var m = Oeffne(anlage);
        PruefungTests.Gib(m, "batterie.schwach", "20");
        Assert.Equal("1 Vorschlag offen", Stand());

        m = Oeffne(anlage);
        PruefungTests.Gib(m, "signalinsel", "aus");
        Assert.Equal("2 Vorschläge offen", Stand());

        // Entschieden ist noch nicht geprüft, solange Werte fehlen.
        m = Oeffne(anlage);
        foreach (var v in m.Vorschlaege)
        {
            v.AnnehmenCommand.Execute(null);
        }

        Assert.Equal("Prüfung offen", Stand());

        m = Oeffne(anlage);
        var soll = m.Sollwerte.ToDictionary(w => w.Id, w => w.Wert!);
        foreach (var f in m.Felder.Where(f => f.Ziel.Id is not ("batterie.schwach" or "signalinsel")))
        {
            PruefungTests.Gib(m, f.Ziel.Id, soll[f.Ziel.Id]);
        }

        // Die Untergrenze ist jetzt bekannt, darum steht «Low Batt» mit neuem Grund nochmals zur Frage.
        Assert.Equal("1 Vorschlag offen", Stand());
        m = Oeffne(anlage);
        m.Vorschlaege.Single(v => v.Entscheid == Entscheid.Offen).AnnehmenCommand.Execute(null);
        Assert.Equal("Geprüft, 2 umstellen", Stand());

        m = Oeffne(anlage);
        PruefungTests.FuelleRichtig(m);
        Assert.Equal("Geprüft", Stand());
    }

    [Fact]
    public void Was_keine_Regel_hat_steht_beim_Stand_dabei()
    {
        PruefungTests.FuelleRichtig(Oeffne(_t.Lege(Zwoelf with { Generator = true }, art: Anlagenart.Bestand)));
        Assert.Equal("Geprüft, 1 ohne Regel", Stand());
    }

    private PruefungModell Oeffne(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Pruefung);
        return Assert.IsType<PruefungModell>(_t.Haupt.Inhalt);
    }

    private string Stand()
    {
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        return _t.Haupt.Anlagen.Single().Stand;
    }
}
