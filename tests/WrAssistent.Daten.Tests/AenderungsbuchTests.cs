using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class AenderungsbuchTests : IDisposable
{
    private static readonly DateTimeOffset Zeit = new(2026, 12, 26, 14, 30, 0, TimeSpan.FromHours(1));

    private readonly Testordner _ordner = new();
    private Datenbank _db;

    public AenderungsbuchTests() => _db = Datenbank.Oeffne(_ordner.Datei());

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private Aenderungsbuch Buch => new(_db);

    private Guid Anlage()
    {
        var anlage = new Anlage(Guid.NewGuid(), "Haus Beispiel", "Meilen", Anlagenart.Neu,
            new Eckdaten("lv-15", "lv-5", 4, 9600, 0.92m, false, false), "", "", "", Zeit);
        new AnlagenSpeicher(_db).Speichere(anlage);
        return anlage.Id;
    }

    internal static Geraetestand Stand(Guid anlage) => new(Guid.NewGuid(), anlage, Zeit, "lv-15", "TEST000001", "1.5",
        new Dictionary<ushort, ushort> { [0] = 5, [340] = 9000, [65535] = 65535 });

    internal static Aenderung Aenderung(Geraetestand stand, DateTimeOffset? zeit = null, Guid? rueck = null) => new(
        Guid.NewGuid(), stand.AnlageId, stand.Id, "nutzungszeiten.soc", "Nutzungszeiten: Batterie", RegelStatus.Offen, 166,
        [12, 12, 100, 12, 12, 12], [12, 12, 12, 12, 12, 12], null, "12, 12, 100, 12, 12, 12 %", "12 %", "",
        Schreibstand.Begonnen, "", zeit ?? Zeit, null, rueck);

    private Aenderung Beginne(Guid anlage, DateTimeOffset? zeit = null, Guid? rueck = null)
    {
        var stand = Stand(anlage);
        var aenderung = Aenderung(stand, zeit, rueck);
        Buch.Beginne(stand, aenderung);
        return aenderung;
    }

    [Fact]
    public void Beginne_ist_nach_einem_Absturz_da()
    {
        var stand = Stand(Anlage());
        var aenderung = Aenderung(stand);
        Buch.Beginne(stand, aenderung);
        var ausfall = _ordner.Stromausfall(_ordner.Datei());

        using var neu = Datenbank.Oeffne(ausfall);
        var buch = new Aenderungsbuch(neu);
        Assert.Equivalent(aenderung, Assert.Single(buch.Alle(stand.AnlageId)), strict: true);
        Assert.Equivalent(stand, buch.Stand(stand.Id), strict: true);
    }

    [Fact]
    public void Beginne_ganz_oder_gar_nicht()
    {
        var fremd = Stand(Guid.NewGuid());
        Assert.Throws<AnlageUnbekannt>(() => Buch.Beginne(fremd, Aenderung(fremd)));

        var stand = Stand(Anlage());
        Assert.Throws<ArgumentException>(() => Buch.Beginne(stand, Aenderung(Stand(stand.AnlageId))));

        Assert.Empty(Buch.Alle());
        Assert.Null(Buch.Stand(fremd.Id));
        Assert.Null(Buch.Stand(stand.Id));
    }

    [Fact]
    public void Merke_haelt_einen_Stand_ohne_Aenderung_fest()
    {
        var stand = Stand(Anlage());

        Buch.Merke(stand);

        Assert.Equivalent(stand, Buch.Stand(stand.Id), strict: true);
        Assert.Empty(Buch.Alle());
        Assert.Throws<AnlageUnbekannt>(() => Buch.Merke(Stand(Guid.NewGuid())));
    }

    [Fact]
    public void Eine_neue_Aenderung_ist_immer_begonnen()
    {
        var stand = Stand(Anlage());

        Assert.Throws<ArgumentException>(() =>
            Buch.Beginne(stand, Aenderung(stand) with { Stand = Schreibstand.Bestaetigt }));

        Assert.Empty(Buch.Alle());
    }

    [Theory]
    [InlineData(Schreibstand.Bestaetigt)]
    [InlineData(Schreibstand.NichtUebernommen)]
    [InlineData(Schreibstand.Abgelehnt)]
    [InlineData(Schreibstand.Ungewiss)]
    public void Beende_nur_einmal(Schreibstand stand)
    {
        var a = Beginne(Anlage());
        ushort[]? gelesen = stand == Schreibstand.Ungewiss ? null : [12, 12, 12, 12, 12, 12];

        Buch.Beende(a.Id, stand, gelesen, "12 %", "Hinweis", Zeit.AddSeconds(3));

        var soll = a with { Stand = stand, Gelesen = gelesen, GelesenText = "12 %", Hinweis = "Hinweis", Beendet = Zeit.AddSeconds(3) };
        Assert.Equivalent(soll, Assert.Single(Buch.Alle(a.AnlageId)), strict: true);
        Assert.Throws<InvalidOperationException>(() =>
            Buch.Beende(a.Id, Schreibstand.Bestaetigt, [1], "", "", Zeit.AddSeconds(4)));
        Assert.Equivalent(soll, Assert.Single(Buch.Alle(a.AnlageId)), strict: true);
    }

    [Fact]
    public void Beende_braucht_ein_Ergebnis()
    {
        var a = Beginne(Anlage());

        Assert.Throws<ArgumentException>(() => Buch.Beende(a.Id, Schreibstand.Begonnen, null, "", "", Zeit));
        Assert.Throws<InvalidOperationException>(() => Buch.Beende(Guid.NewGuid(), Schreibstand.Ungewiss, null, "", "", Zeit));
    }

    // 15:00 in Zürich liegt vor 14:30 in London.
    [Fact]
    public void Neuste_zuerst_und_nur_die_eigene_Anlage()
    {
        var (anlage, andere) = (Anlage(), Anlage());
        var spaet = Beginne(anlage, new DateTimeOffset(2026, 12, 26, 14, 30, 0, TimeSpan.Zero));
        var frueh = Beginne(anlage, new DateTimeOffset(2026, 12, 26, 15, 0, 0, TimeSpan.FromHours(1)));
        Beginne(andere);

        Assert.Equal([spaet.Id, frueh.Id], Buch.Alle(anlage).Select(a => a.Id));
        Assert.Equal(3, Buch.Alle().Count);
    }

    [Fact]
    public void Anlage_loeschen_nimmt_Staende_und_Aenderungen_mit()
    {
        var anlage = Anlage();
        var erste = Beginne(anlage);
        var zweite = Beginne(anlage, rueck: erste.Id);
        Assert.Equal(erste.Id, Buch.Alle(anlage)[0].MachtRueckgaengig);

        new AnlagenSpeicher(_db).Loesche(anlage);

        Assert.Empty(Buch.Alle());
        Assert.Null(Buch.Stand(erste.GeraetestandId));
        Assert.Null(Buch.Stand(zweite.GeraetestandId));
    }
}
