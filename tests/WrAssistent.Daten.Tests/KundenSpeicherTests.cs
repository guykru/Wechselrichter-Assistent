using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class KundenSpeicherTests : IDisposable
{
    private static readonly DateTimeOffset Zeit = new(2026, 12, 26, 14, 30, 0, TimeSpan.FromHours(1));

    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly KundenSpeicher _kunden;
    private readonly AnlagenSpeicher _anlagen;
    private readonly VerlaufSpeicher _verlauf;

    public KundenSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _kunden = new KundenSpeicher(_db);
        _anlagen = new AnlagenSpeicher(_db);
        _verlauf = new VerlaufSpeicher(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private Kunde Kunde(string name = "Familie Beispiel")
    {
        var kunde = new Kunde(Guid.NewGuid(), name, "Musterweg 1, 8706 Meilen", "000 000 00 01", "beispiel@example.com",
            "Schlüssel beim Nachbarn");
        _kunden.Speichere(kunde);
        return kunde;
    }

    private Anlage Anlage(Kunde? kunde = null, string name = "Haus Beispiel")
    {
        var anlage = new Anlage(Guid.NewGuid(), name, "Meilen", Anlagenart.Neu,
            new Eckdaten("lv-12", "lv-5", 4, 9600, 0.92m, false, false), "", "", "", Zeit);
        _anlagen.Speichere(anlage);
        if (kunde is not null)
            _kunden.OrdneZu(anlage.Id, kunde.Id);
        return anlage;
    }

    private Guid Protokoll(Guid anlage, DateTimeOffset zeit, Verlaufsart art = Verlaufsart.Einstellprotokoll,
        byte inhalt = 1, string text = "")
    {
        var id = Guid.NewGuid();
        _verlauf.SpeichereProtokoll(new Verlaufseintrag(id, null, anlage, art, zeit, text, "protokoll.pdf"), [inhalt]);
        return id;
    }

    [Fact]
    public void Kunden_kommen_nach_Namen_sortiert_zurueck()
    {
        var m = Kunde("Muster Holzbau");
        var b = Kunde();

        Assert.Equal([b, m], _kunden.Alle());
    }

    [Fact]
    public void Speichern_aendert_den_Kunden_und_laesst_seine_Anlagen()
    {
        var kunde = Kunde();
        var anlage = Anlage(kunde);

        _kunden.Speichere(kunde with { Telefon = "" });

        Assert.Equal("", Assert.Single(_kunden.Alle()).Telefon);
        Assert.Equal(kunde.Id, _kunden.Zuordnung()[anlage.Id]);
    }

    [Fact]
    public void Eckdaten_speichern_laesst_die_Zuordnung_stehen()
    {
        var kunde = Kunde();
        var anlage = Anlage(kunde);

        _anlagen.Speichere(anlage with { Name = "Anderer Name" });

        Assert.Equal(kunde.Id, _kunden.Zuordnung()[anlage.Id]);
    }

    [Fact]
    public void Ohne_Kunde_fehlt_die_Anlage_in_der_Zuordnung()
    {
        Anlage();

        Assert.Empty(_kunden.Zuordnung());
    }

    [Fact]
    public void Zuordnen_verlangt_Anlage_und_Kunde()
    {
        var anlage = Anlage();

        Assert.Throws<AnlageUnbekannt>(() => _kunden.OrdneZu(Guid.NewGuid(), Kunde().Id));
        Assert.Throws<KundeUnbekannt>(() => _kunden.OrdneZu(anlage.Id, Guid.NewGuid()));
        Assert.Empty(_kunden.Zuordnung());
    }

    [Fact]
    public void Ein_Kunde_braucht_einen_Namen() =>
        Assert.Throws<ArgumentException>(() => Kunde(" "));

    [Fact]
    public void Loeschen_nimmt_Anlagen_und_Verlauf_mit_und_sonst_nichts()
    {
        var weg = Kunde();
        var bleibt = Kunde("Hof Vorlage");
        Protokoll(Anlage(weg).Id, Zeit);
        _verlauf.NotiereBesuch(weg.Id, null, Zeit, "Vor Ort");
        var andere = Anlage(bleibt, "Stall");
        Protokoll(andere.Id, Zeit);
        var ohne = Anlage(name: "Haus Bestand");

        _kunden.Loesche(weg.Id);

        Assert.Equal([bleibt], _kunden.Alle());
        Assert.Equal([ohne, andere], _anlagen.Alle());
        Assert.Equal(andere.Id, Assert.Single(_verlauf.Alle()).AnlageId);
    }

    [Fact]
    public void Neue_Anlage_mit_neuem_Kunden_entsteht_ganz_oder_gar_nicht()
    {
        var neuer = new Kunde(Guid.NewGuid(), "Familie Beispiel", "", "", "", "");
        var anlage = Anlage() with { Id = Guid.NewGuid(), Name = "Neu" };

        Assert.Throws<KundeUnbekannt>(() => _kunden.LegeAn(anlage, neuer, Guid.NewGuid()));
        Assert.Throws<AnlageUnbekannt>(() => _kunden.OrdneZu(Guid.NewGuid(), neuer.Id, neuer));
        Assert.Empty(_kunden.Alle());
        Assert.Single(_anlagen.Alle());

        _kunden.LegeAn(anlage, neuer, neuer.Id);

        Assert.Equal(neuer.Id, _kunden.Zuordnung()[anlage.Id]);
        Assert.Contains(anlage, _anlagen.Alle());
    }

    // Gelöschte Zeilen blieben sonst als lesbare Bytes in der Datei, im WAL und in jedem neuen Backup.
    [Theory]
    [InlineData("kunde")]
    [InlineData("anlage")]
    [InlineData("protokoll")]
    [InlineData("ersetzt")]
    public void Geloeschtes_steht_nirgends_mehr(string was)
    {
        var kunde = Kunde("Geheimname Beispiel");
        var anlage = Anlage(kunde, "Geheimname Haus");
        var pdf = new byte[60_000];
        for (var i = 0; i + 16 < pdf.Length; i += 16)
            "Geheimname PDF  "u8.CopyTo(pdf.AsSpan(i));
        var id = Guid.NewGuid();
        _verlauf.SpeichereProtokoll(new Verlaufseintrag(id, null, anlage.Id, Verlaufsart.Pruefbericht, Zeit, "", "p.pdf"), pdf);
        Assert.True(Steht("Geheimname PDF"));

        switch (was)
        {
            case "kunde": _kunden.Loesche(kunde.Id); break;
            case "anlage": _anlagen.Loesche(anlage.Id); break;
            case "protokoll": _verlauf.Loesche(id); break;
            default: Protokoll(anlage.Id, Zeit, Verlaufsart.Pruefbericht); break;
        }

        Assert.False(Steht("Geheimname PDF"));
        Assert.Equal(was is not ("kunde" or "anlage"), Steht("Geheimname Haus"));
        Assert.Equal(was != "kunde", Steht("Geheimname Beispiel"));
        var kopie = _ordner.Datei("kopie.db");
        _db.Schnappschuss(kopie);
        Assert.False(Enthaelt(kopie, "Geheimname PDF"));
    }

    private bool Steht(string text) => new[] { "", "-wal" }.Any(e => Enthaelt(_ordner.Datei() + e, text));

    private static bool Enthaelt(string pfad, string text) => File.Exists(pfad)
        && Testordner.Lies(pfad).AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(text)) >= 0;

    [Fact]
    public void Verlauf_steht_mit_dem_Neusten_zuerst()
    {
        var kunde = Kunde();
        var anlage = Anlage(kunde);
        _verlauf.NotiereBesuch(kunde.Id, anlage.Id, Zeit.AddDays(-3), "Netzladung kontrolliert");
        Protokoll(anlage.Id, Zeit);
        _verlauf.NotiereBesuch(kunde.Id, null, Zeit.AddDays(-1), "Offerte besprochen");
        Protokoll(Anlage(Kunde("Hof Vorlage"), "Stall").Id, Zeit);

        var verlauf = _verlauf.Kunde(kunde.Id);

        Assert.Equal([Verlaufsart.Einstellprotokoll, Verlaufsart.Besuch, Verlaufsart.Besuch], verlauf.Select(e => e.Art));
        Assert.Equal(["", "Offerte besprochen", "Netzladung kontrolliert"], verlauf.Select(e => e.Text));
        Assert.Equal([anlage.Id, null, anlage.Id], verlauf.Select(e => e.AnlageId));
        Assert.Equal(Zeit, verlauf[0].Zeit);
    }

    [Fact]
    public void Der_Verlauf_zieht_mit_der_Anlage_um()
    {
        var alt = Kunde();
        var neu = Kunde("Hof Vorlage");
        var anlage = Anlage(alt);
        Protokoll(anlage.Id, Zeit);
        _verlauf.NotiereBesuch(alt.Id, anlage.Id, Zeit, "Vor Ort");

        _kunden.OrdneZu(anlage.Id, neu.Id);

        Assert.Empty(_verlauf.Kunde(alt.Id));
        Assert.Equal(2, _verlauf.Kunde(neu.Id).Count);
    }

    [Fact]
    public void Am_selben_Tag_ersetzt_ein_Protokoll_das_vorherige()
    {
        var anlage = Anlage(Kunde());
        Protokoll(anlage.Id, Zeit.AddDays(-1), inhalt: 1);
        var alt = Protokoll(anlage.Id, Zeit, inhalt: 2);
        var bericht = Protokoll(anlage.Id, Zeit, Verlaufsart.Pruefbericht, inhalt: 3);
        var neu = Protokoll(anlage.Id, Zeit.AddHours(1), inhalt: 4);

        Assert.Equal(3, _verlauf.Alle().Count);
        Assert.Null(_verlauf.Pdf(alt));
        Assert.Equal([3], _verlauf.Pdf(bericht));
        Assert.Equal([4], _verlauf.Pdf(neu));
    }

    [Fact]
    public void Ein_Besuch_laesst_sich_loeschen()
    {
        var kunde = Kunde();
        _verlauf.NotiereBesuch(kunde.Id, null, Zeit, "Vertippt");

        _verlauf.Loesche(_verlauf.Alle().Single().Id);

        Assert.Empty(_verlauf.Alle());
    }

    [Fact]
    public void Verlauf_zu_geloeschter_Anlage_gibt_eine_klare_Meldung() =>
        Assert.Throws<AnlageUnbekannt>(() => Protokoll(Guid.NewGuid(), Zeit));
}
