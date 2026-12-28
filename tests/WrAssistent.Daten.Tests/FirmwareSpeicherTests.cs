using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

public sealed class FirmwareSpeicherTests : IDisposable
{
    private static readonly DateTimeOffset Zeit = new(2026, 12, 28, 10, 0, 0, TimeSpan.FromHours(1));

    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly FirmwareSpeicher _firmware;

    public FirmwareSpeicherTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _firmware = new FirmwareSpeicher(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    private static Anlage Lege(Datenbank db)
    {
        var anlage = new Anlage(Guid.NewGuid(), "Haus Beispiel", "Meilen", Anlagenart.Bestand,
            new Eckdaten("lv-15", "lv-5", 4, 9600, 0.92m, false, false), "", "", "", Zeit);
        new AnlagenSpeicher(db).Speichere(anlage);
        return anlage;
    }

    private static Firmwarefreigabe Freigabe(string typ = "", string main = "2005-1128-1807") =>
        new("lv-15", typ, main, "", "E-Mail von Deye", Zeit);

    [Fact]
    public void Der_neuste_Stand_ersetzt_den_alten()
    {
        var anlage = Lege(_db);
        var alt = new Firmwarestand(anlage.Id, "lv-15", "TEST000001", "2005-1128-1807", "1001-C047", Zeit);
        _firmware.Merke(alt);
        var neu = alt with { Main = "2005-1130-1807", Zeit = Zeit.AddDays(1) };
        _firmware.Merke(neu);

        Assert.Equal(neu, Assert.Single(_firmware.Staende()).Value);
    }

    [Fact]
    public void Der_Stand_verschwindet_mit_der_Anlage_und_braucht_eine()
    {
        var anlage = Lege(_db);
        var stand = new Firmwarestand(anlage.Id, "lv-15", "", "2005-1128-1807", "1001-C047", Zeit);
        _firmware.Merke(stand);
        new AnlagenSpeicher(_db).Loesche(anlage.Id);

        Assert.Empty(_firmware.Staende());
        Assert.Throws<AnlageUnbekannt>(() => _firmware.Merke(stand));
    }

    [Fact]
    public void Freigaben_je_Modell_und_Bezeichnung()
    {
        _firmware.Speichere(Freigabe());
        _firmware.Speichere(Freigabe("SUN-15K-SG05LP3-EU-SM2"));

        Assert.Equal([Freigabe(), Freigabe("SUN-15K-SG05LP3-EU-SM2")], _firmware.Freigaben());
        Assert.Throws<FreigabeVorhanden>(() => _firmware.Speichere(Freigabe("sun-15k-sg05lp3-eu-sm2")));

        _firmware.Loesche(Freigabe());
        Assert.Equal("SUN-15K-SG05LP3-EU-SM2", Assert.Single(_firmware.Freigaben()).Geraetetyp);
    }

    [Fact]
    public void Aendern_ersetzt_auch_mit_neuer_Bezeichnung_und_verliert_beim_Scheitern_nichts()
    {
        _firmware.Speichere(Freigabe());
        _firmware.Speichere(Freigabe("A"), Freigabe());
        Assert.Equal(Freigabe("A"), Assert.Single(_firmware.Freigaben()));

        _firmware.Speichere(Freigabe("B"));
        Assert.Throws<FreigabeVorhanden>(() => _firmware.Speichere(Freigabe("B", "2005-1130-1807"), Freigabe("A")));
        Assert.Equal([Freigabe("A"), Freigabe("B")], _firmware.Freigaben());
    }

    // Der Vergleich übergeht Striche und Leerschläge. Zwei solche Einträge wären für ihn derselbe.
    [Theory]
    [InlineData("SUN-15K-SG05LP3-EU", "sun 15k sg05lp3 eu")]
    [InlineData("", " - ")]
    public void Anders_geschrieben_ist_dieselbe_Bezeichnung(string erste, string zweite)
    {
        _firmware.Speichere(Freigabe(erste));
        Assert.Throws<FreigabeVorhanden>(() => _firmware.Speichere(Freigabe(zweite)));
        Assert.Equal(Freigabe(erste), Assert.Single(_firmware.Freigaben()));

        // Sich selbst darf ein Eintrag ersetzen, mit derselben oder einer anderen Schreibweise.
        _firmware.Speichere(Freigabe(erste, "2005-1130-1807"), Freigabe(erste));
        _firmware.Speichere(Freigabe(zweite), Freigabe(erste));
        Assert.Equal(Freigabe(zweite), Assert.Single(_firmware.Freigaben()));

        // Ein anderes Modell ist nicht betroffen.
        _firmware.Speichere(Freigabe(erste) with { ModellId = "lv-12" });
        Assert.Equal(2, _firmware.Freigaben().Count);
    }

    [Fact]
    public void Ohne_Quelle_keine_Freigabe()
    {
        Assert.Throws<ArgumentException>(() => _firmware.Speichere(Freigabe() with { Quelle = " " }));
        Assert.Empty(_firmware.Freigaben());
    }

    [Fact]
    public void Anlagen_von_Stand_9_bleiben_und_haben_noch_keinen_Stand()
    {
        var pfad = _ordner.Datei("alt.db");
        Anlage anlage;
        using (var alt = Datenbank.Oeffne(pfad, [.. Datenbank.Migrationen.Take(9)]))
        {
            anlage = Lege(alt);
        }

        using var db = Datenbank.Oeffne(pfad);
        Assert.Equal(anlage, Assert.Single(new AnlagenSpeicher(db).Alle()));
        Assert.Empty(new FirmwareSpeicher(db).Staende());
    }
}
