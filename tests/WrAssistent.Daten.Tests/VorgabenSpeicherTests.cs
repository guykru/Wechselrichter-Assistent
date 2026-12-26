using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class VorgabenSpeicherTests : IDisposable
{
    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly VorgabenSpeicher _vorgaben;

    public VorgabenSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _vorgaben = new VorgabenSpeicher(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private static readonly Vorgabe Beispiel = new("modell-a", "batterie-b", 4, "ladestrom", "123",
        new DateTimeOffset(2026, 3, 29, 2, 30, 15, TimeSpan.FromHours(2)).AddTicks(1234567));

    private Vorgabe? Lies(Vorgabe v) => _vorgaben.Lies(v.ModellId, v.BatterieId, v.Module, v.SollwertId);

    [Fact]
    public void Vorgabe_gilt_nur_fuer_genau_diese_Kombination()
    {
        _vorgaben.Speichere(Beispiel);

        Assert.Equal(Beispiel, Lies(Beispiel));
        Assert.Equal(Beispiel.Zeit.Offset, Lies(Beispiel)!.Zeit.Offset);
        Assert.Null(Lies(Beispiel with { ModellId = "modell-b" }));
        Assert.Null(Lies(Beispiel with { BatterieId = "batterie-a" }));
        Assert.Null(Lies(Beispiel with { Module = 3 }));
        Assert.Null(Lies(Beispiel with { SollwertId = "entladestrom" }));
    }

    [Fact]
    public void Der_neuste_Wert_ersetzt_den_alten()
    {
        var neu = Beispiel with { Wert = "99.5", Zeit = Beispiel.Zeit.AddDays(1) };
        _vorgaben.Speichere(Beispiel);
        _vorgaben.Speichere(neu);

        Assert.Equal(neu, Assert.Single(_vorgaben.Alle()));
    }

    [Fact]
    public void Alle_sind_geordnet_und_einzeln_loeschbar()
    {
        Vorgabe[] erwartet =
        [
            Beispiel with { Module = 1 }, Beispiel with { SollwertId = "entladestrom" }, Beispiel,
            Beispiel with { ModellId = "modell-b" },
        ];
        foreach (var vorgabe in erwartet.Reverse())
            _vorgaben.Speichere(vorgabe);
        Assert.Equal(erwartet, _vorgaben.Alle());

        _vorgaben.Loesche(Beispiel.ModellId, Beispiel.BatterieId, Beispiel.Module, Beispiel.SollwertId);
        _vorgaben.Loesche("gibt", "es", 0, "nicht");

        Assert.Equal(erwartet.Where(v => v != Beispiel), _vorgaben.Alle());
    }

    [Fact]
    public void Vorgabe_ueberlebt_Neustart_und_das_Loeschen_aller_Anlagen()
    {
        var anlagen = new AnlagenSpeicher(_db);
        var id = Guid.NewGuid();
        anlagen.Speichere(new Anlage(id, "A", "O", Anlagenart.Neu,
            new Eckdaten(Beispiel.ModellId, Beispiel.BatterieId, Beispiel.Module, 1, null, false, false), "", "", "",
            Beispiel.Zeit));
        _vorgaben.Speichere(Beispiel);

        anlagen.Loesche(id);
        _db.Dispose();

        using var db = Datenbank.Oeffne(_ordner.Datei());
        Assert.Equal(Beispiel, Assert.Single(new VorgabenSpeicher(db).Alle()));
    }
}
