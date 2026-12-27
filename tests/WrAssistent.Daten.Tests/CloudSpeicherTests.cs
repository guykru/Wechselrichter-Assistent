using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class CloudSpeicherTests : IDisposable
{
    private static readonly DateTimeOffset Zeit = new(2026, 12, 27, 12, 0, 0, TimeSpan.FromHours(1));

    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly CloudSpeicher _cloud;

    public CloudSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _cloud = new CloudSpeicher(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private static Anlage Neue(string name = "Haus Beispiel") => new(Guid.NewGuid(), name, "Meilen", Anlagenart.Bestand,
        new Eckdaten("", "", 0, 0, null, false, false), "", "", "", Zeit);

    private static Kunde NeuerKunde(string name = "Familie Beispiel") => new(Guid.NewGuid(), name, "", "", "", "");

    [Fact]
    public void Zwei_Anlagen_kommen_zu_einem_neuen_Kunden_und_bleiben_verknuepft()
    {
        var kunde = NeuerKunde();
        var (a, b) = (Neue("Haus"), Neue("Scheune"));

        _cloud.Uebernimm(
        [
            new(new("Deye", 10), a.Id, a, kunde, kunde.Id),
            new(new("Solarman", 10), b.Id, b, kunde, kunde.Id),
        ]);

        Assert.Equal(kunde, Assert.Single(new KundenSpeicher(_db).Alle()));
        Assert.Equal([a, b], new AnlagenSpeicher(_db).Alle());
        Assert.All(new KundenSpeicher(_db).Zuordnung().Values, k => Assert.Equal(kunde.Id, k));
        Assert.Equal(new Dictionary<Cloudnummer, Guid> { [new("Deye", 10)] = a.Id, [new("Solarman", 10)] = b.Id },
            _cloud.Zuordnung());
    }

    [Fact]
    public void Eine_vorhandene_Anlage_wird_nur_verknuepft()
    {
        var anlage = Neue();
        new AnlagenSpeicher(_db).Speichere(anlage);

        _cloud.Uebernimm([new(new("Deye", 10), anlage.Id)]);

        Assert.Equal(anlage, Assert.Single(new AnlagenSpeicher(_db).Alle()));
        Assert.Empty(new KundenSpeicher(_db).Zuordnung());
        Assert.Equal(anlage.Id, _cloud.Zuordnung()[new("Deye", 10)]);
    }

    [Fact]
    public void Scheitert_eine_Anlage_ist_gar_nichts_gespeichert()
    {
        var kunde = NeuerKunde();
        var anlage = Neue();

        Assert.Throws<AnlageUnbekannt>(() => _cloud.Uebernimm(
            [new(new("Deye", 10), anlage.Id, anlage, kunde, kunde.Id), new(new("Deye", 11), Guid.NewGuid())]));
        var ohneKunde = Neue();
        Assert.Throws<KundeUnbekannt>(() => _cloud.Uebernimm(
            [new(new("Deye", 12), ohneKunde.Id, ohneKunde, null, Guid.NewGuid())]));

        Assert.Empty(new KundenSpeicher(_db).Alle());
        Assert.Empty(new AnlagenSpeicher(_db).Alle());
        Assert.Empty(_cloud.Zuordnung());
    }

    [Fact]
    public void Mit_der_Anlage_verschwindet_die_Verknuepfung()
    {
        var anlage = Neue();
        new AnlagenSpeicher(_db).Speichere(anlage);
        _cloud.Uebernimm([new(new("Deye", 10), anlage.Id)]);

        new AnlagenSpeicher(_db).Loesche(anlage.Id);

        Assert.Empty(_cloud.Zuordnung());
    }

    [Fact]
    public void Anlagen_von_Stand_8_bleiben_und_sind_noch_nicht_verknuepft()
    {
        var pfad = _ordner.Datei("alt.db");
        var anlage = Neue();
        using (var alt = Datenbank.Oeffne(pfad, [.. Datenbank.Migrationen.Take(8)]))
        {
            new AnlagenSpeicher(alt).Speichere(anlage);
        }

        using var db = Datenbank.Oeffne(pfad);
        Assert.Equal(anlage, Assert.Single(new AnlagenSpeicher(db).Alle()));
        Assert.Empty(new CloudSpeicher(db).Zuordnung());
    }
}
