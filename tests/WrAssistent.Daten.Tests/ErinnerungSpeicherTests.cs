namespace WrAssistent.Daten.Tests;

public sealed class ErinnerungSpeicherTests : IDisposable
{
    private static readonly DateTimeOffset Zeit = new(2026, 12, 26, 14, 30, 0, TimeSpan.FromHours(1));

    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly KundenSpeicher _kunden;
    private readonly ErinnerungSpeicher _erinnerungen;

    public ErinnerungSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _kunden = new KundenSpeicher(_db);
        _erinnerungen = new ErinnerungSpeicher(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private Kunde Kunde(string name = "Familie Beispiel")
    {
        var kunde = new Kunde(Guid.NewGuid(), name, "", "", "", "");
        _kunden.Speichere(kunde);
        return kunde;
    }

    [Fact]
    public void Eine_Erinnerung_bleibt_mit_Tag_und_Text_gespeichert()
    {
        var kunde = Kunde();

        var neu = _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "Netzladestrom erhöhen");

        var gelesen = Assert.Single(_erinnerungen.Kunde(kunde.Id));
        Assert.Equal(neu, gelesen);
        Assert.Equal((kunde.Id, new DateOnly(2027, 3, 12), "Netzladestrom erhöhen", null),
            (gelesen.KundeId, gelesen.Faellig, gelesen.Text, gelesen.Erledigt));
    }

    [Fact]
    public void Offene_kommen_nach_Tag_sortiert_das_Aelteste_zuerst()
    {
        var kunde = Kunde();
        var anderer = Kunde("Muster Holzbau");
        _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "später");
        _erinnerungen.Merke(anderer.Id, new DateOnly(2026, 11, 2), "früher");
        _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 1, 5), "dazwischen");

        Assert.Equal(["früher", "dazwischen", "später"], _erinnerungen.Offene().Select(e => e.Text));
    }

    [Fact]
    public void Erledigte_sind_nicht_mehr_offen_und_bleiben_beim_Kunden_stehen()
    {
        var kunde = Kunde();
        var erinnerung = _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "Kontrolle");

        _erinnerungen.Erledige(erinnerung.Id, Zeit);

        Assert.Empty(_erinnerungen.Offene());
        Assert.Equal(Zeit, Assert.Single(_erinnerungen.Kunde(kunde.Id)).Erledigt);
    }

    [Fact]
    public void Wer_zweimal_erledigt_behaelt_die_erste_Zeit()
    {
        var kunde = Kunde();
        var erinnerung = _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "Kontrolle");

        _erinnerungen.Erledige(erinnerung.Id, Zeit);
        _erinnerungen.Erledige(erinnerung.Id, Zeit.AddDays(3));

        Assert.Equal(Zeit, Assert.Single(_erinnerungen.Kunde(kunde.Id)).Erledigt);
    }

    [Fact]
    public void Loeschen_entfernt_nur_diese_Erinnerung()
    {
        var kunde = Kunde();
        var weg = _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "weg");
        _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 13), "bleibt");

        _erinnerungen.Loesche(weg.Id);

        Assert.Equal("bleibt", Assert.Single(_erinnerungen.Kunde(kunde.Id)).Text);
    }

    [Fact]
    public void Mit_dem_Kunden_verschwinden_seine_Erinnerungen()
    {
        var kunde = Kunde();
        var anderer = Kunde("Muster Holzbau");
        _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "weg");
        _erinnerungen.Merke(anderer.Id, new DateOnly(2027, 3, 13), "bleibt");

        _kunden.Loesche(kunde.Id);

        Assert.Equal("bleibt", Assert.Single(_erinnerungen.Offene()).Text);
    }

    [Fact]
    public void Ohne_Text_wird_nichts_gemerkt()
    {
        var kunde = Kunde();

        Assert.Throws<ArgumentException>(() => _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "  "));

        Assert.Empty(_erinnerungen.Offene());
    }

    [Fact]
    public void Ein_geloeschter_Kunde_bekommt_keine_Erinnerung()
    {
        var kunde = Kunde();
        _kunden.Loesche(kunde.Id);

        Assert.Throws<KundeUnbekannt>(() => _erinnerungen.Merke(kunde.Id, new DateOnly(2027, 3, 12), "Kontrolle"));
    }
}
