using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class KontrollSpeicherTests : IDisposable
{
    private static readonly DateTimeOffset Zeit = new(2026, 10, 12, 9, 14, 0, TimeSpan.FromHours(2));

    private readonly Testordner _ordner = new();

    public void Dispose() => _ordner.Dispose();

    private static Anlage Anlage(AnlagenSpeicher speicher)
    {
        var anlage = new Anlage(Guid.NewGuid(), "Haus Beispiel", "Meilen", Anlagenart.Neu,
            new Eckdaten("lv-15", "lv-5", 4, 9600, 0.92m, false, false), "", "", "", Zeit);
        speicher.Speichere(anlage);
        return anlage;
    }

    [Fact]
    public void Die_letzte_Kontrolle_einer_Anlage_ist_die_neuste()
    {
        using var db = Datenbank.Oeffne(_ordner.Datei());
        var speicher = new KontrollSpeicher(db);
        var anlage = Anlage(new AnlagenSpeicher(db));
        Assert.Null(speicher.Letzte(anlage.Id));

        speicher.Merke(new Kontrolle(Guid.NewGuid(), anlage.Id, Zeit, "{\"a\":1}"));
        var neu = new Kontrolle(Guid.NewGuid(), anlage.Id, Zeit.AddDays(365), "{\"a\":2}");
        speicher.Merke(neu);

        Assert.Equal(neu, speicher.Letzte(anlage.Id));
        Assert.Null(speicher.Letzte(Guid.NewGuid()));
    }

    [Fact]
    public void Eine_zweite_Kontrolle_am_selben_Tag_ersetzt_die_erste()
    {
        using var db = Datenbank.Oeffne(_ordner.Datei());
        var speicher = new KontrollSpeicher(db);
        var anlage = Anlage(new AnlagenSpeicher(db));
        speicher.Merke(new Kontrolle(Guid.NewGuid(), anlage.Id, Zeit, "erste"));

        speicher.Merke(new Kontrolle(Guid.NewGuid(), anlage.Id, Zeit.AddHours(3), "zweite"));

        Assert.Equal("zweite", speicher.Letzte(anlage.Id)!.Stand);
        Assert.Equal(1L, Testordner.Sql(_ordner.Datei(), "SELECT count(*) FROM kontrollen"));
    }

    [Fact]
    public void Mit_der_Anlage_verschwinden_ihre_Kontrollen()
    {
        using var db = Datenbank.Oeffne(_ordner.Datei());
        var anlagen = new AnlagenSpeicher(db);
        var anlage = Anlage(anlagen);
        new KontrollSpeicher(db).Merke(new Kontrolle(Guid.NewGuid(), anlage.Id, Zeit, "x"));

        anlagen.Loesche(anlage.Id);

        Assert.Equal(0L, Testordner.Sql(_ordner.Datei(), "SELECT count(*) FROM kontrollen"));
    }

    [Fact]
    public void Ohne_Anlage_wird_nichts_gemerkt()
    {
        using var db = Datenbank.Oeffne(_ordner.Datei());

        Assert.Throws<AnlageUnbekannt>(() =>
            new KontrollSpeicher(db).Merke(new Kontrolle(Guid.NewGuid(), Guid.NewGuid(), Zeit, "x")));
    }

    // Der ausgelieferte Stand 7 kannte die Art «Kontrollbericht» nicht. Die Tabelle wird dafür neu aufgebaut.
    [Fact]
    public void Der_Verlauf_von_Stand_7_bleibt_samt_PDF_und_nimmt_Kontrollberichte_an()
    {
        var pfad = _ordner.Datei();
        Guid anlageId, kundeId, protokoll;
        using (var alt = Datenbank.Oeffne(pfad, [.. Datenbank.Migrationen.Take(7)]))
        {
            var anlage = Anlage(new AnlagenSpeicher(alt));
            var kunde = new Kunde(Guid.NewGuid(), "Familie Beispiel", "", "", "", "");
            new KundenSpeicher(alt).Speichere(kunde);
            new KundenSpeicher(alt).OrdneZu(anlage.Id, kunde.Id);
            (anlageId, kundeId, protokoll) = (anlage.Id, kunde.Id, Guid.NewGuid());
            var verlauf = new VerlaufSpeicher(alt);
            verlauf.NotiereBesuch(kunde.Id, null, Zeit.AddDays(-2), "Besuch beim Kunden");
            verlauf.NotiereBesuch(kunde.Id, anlage.Id, Zeit.AddDays(-1), "Besuch bei der Anlage");
            verlauf.SpeichereProtokoll(new Verlaufseintrag(protokoll, null, anlage.Id, Verlaufsart.Einstellprotokoll,
                Zeit, "Alle 11 Schritte eingestellt.", "p.pdf"), [37, 80, 68, 70]);
        }

        using var db = Datenbank.Oeffne(pfad);
        var neu = new VerlaufSpeicher(db);

        Assert.Equal(["Alle 11 Schritte eingestellt.", "Besuch bei der Anlage", "Besuch beim Kunden"],
            neu.Kunde(kundeId).Select(e => e.Text));
        Assert.Equal([37, 80, 68, 70], neu.Pdf(protokoll));
        var bericht = new Verlaufseintrag(Guid.NewGuid(), null, anlageId, Verlaufsart.Kontrollbericht,
            Zeit.AddDays(1), "In Ordnung.", "k.pdf");
        neu.SpeichereProtokoll(bericht, [1, 2]);
        Assert.Equal(bericht, neu.Kunde(kundeId)[0]);

        // Die Regeln der Tabelle gelten weiter.
        Assert.ThrowsAny<Exception>(() => Testordner.Sql(pfad,
            $"INSERT INTO verlauf VALUES ('x', NULL, '{anlageId}', 'Unsinn', 'z', '', '', NULL)"));
        Assert.ThrowsAny<Exception>(() => Testordner.Sql(pfad,
            "INSERT INTO verlauf VALUES ('y', NULL, NULL, 'Besuch', 'z', '', '', NULL)"));
        new AnlagenSpeicher(db).Loesche(anlageId);
        Assert.Equal(["Besuch beim Kunden"], neu.Kunde(kundeId).Select(e => e.Text));
    }
}
