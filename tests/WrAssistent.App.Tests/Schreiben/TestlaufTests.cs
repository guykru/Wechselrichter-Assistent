using WrAssistent.App.Schreiben;
using WrAssistent.Daten;
using WrAssistent.DeyeSchreiben;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests.Schreiben;

public sealed class TestlaufTests
{
    private const string Schwach = "batterie.schwach";
    private static readonly DateTimeOffset Zeit = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    private int _minute;

    private Aenderung Neu(Schreibstand stand = Schreibstand.Bestaetigt, Guid? zurueck = null, ushort? gelesen = 10) =>
        new(Guid.NewGuid(), Guid.Empty, Guid.Empty, Schwach, "Low Batt", RegelStatus.Bestaetigt, 117, [9], [10],
            gelesen is { } g ? [g] : null, "9 %", "10 %", "", stand, "", Zeit.AddMinutes(_minute++), null, zurueck);

    private static Testlauf Lauf(params Aenderung[] davor) => Testlauf.Beginne(Guid.NewGuid(), Zeit, davor);

    [Fact]
    public void Reihenfolge_nennt_jede_Einstellung_einmal_und_die_Stroeme_zuletzt()
    {
        var karte = Schreibkarte.Eingebettet.Register;

        Assert.Equal(karte.Select(e => e.Id).Order(), Testlauf.Reihenfolge.Order());
        Assert.Equal("solar.max", Testlauf.Reihenfolge[0]);
        Assert.Equal(karte.Where(e => e.Strom is not null).Select(e => e.Id).Order(),
            Testlauf.Reihenfolge.TakeLast(3).Order());
    }

    [Fact]
    public void Bestanden_erst_mit_Hinweg_Rueckweg_und_zwei_Blicken_aufs_Display()
    {
        var lauf = Lauf();
        var hin = Neu();
        var rueck = Neu(zurueck: hin.Id);

        Assert.Equal(Einzelstand.Offen, lauf.Stand(Schwach, [hin]));
        Assert.Equal(hin, lauf.OffeneSicht([hin], null));
        lauf = lauf.Mit(new Sicht(hin.Id, true, Zeit));
        Assert.Equal(Einzelstand.Geschrieben, lauf.Stand(Schwach, [hin]));
        Assert.Null(lauf.OffeneSicht([hin], null));
        Assert.Equal(Einzelstand.Geschrieben, lauf.Stand(Schwach, [rueck, hin]));
        lauf = lauf.Mit(new Sicht(rueck.Id, true, Zeit));
        Assert.Equal(Einzelstand.Bestanden, lauf.Stand(Schwach, [rueck, hin]));
        Assert.Null(lauf.Stoppgrund([rueck, hin]));
    }

    [Fact]
    public void Aenderungen_von_vorher_zaehlen_nicht()
    {
        var alt = Neu();
        var lauf = Lauf(alt);

        Assert.Null(lauf.OffeneSicht([alt], null));
        Assert.Empty(lauf.Eigene([alt]));
    }

    [Fact]
    public void Display_zeigt_etwas_anderes_stoppt()
    {
        var hin = Neu();
        var lauf = Lauf().Mit(new Sicht(hin.Id, false, Zeit));

        Assert.Contains("Low Batt", lauf.Stoppgrund([hin]));
        Assert.Equal(Einzelstand.Offen, lauf.Stand(Schwach, [hin]));
    }

    [Theory]
    [InlineData(Schreibstand.NichtUebernommen, 7, true)]
    [InlineData(Schreibstand.NichtUebernommen, 9, false)] // Der alte Wert steht noch da, etwa bei aktiver Sperre.
    [InlineData(Schreibstand.NichtUebernommen, null, false)] // Nichts gesendet.
    [InlineData(Schreibstand.Abgelehnt, 9, false)]
    public void Unerwarteter_Wert_stoppt(Schreibstand stand, int? gelesen, bool stoppt)
    {
        var a = Neu(stand, gelesen: (ushort?)gelesen);

        Assert.Equal(stoppt, Lauf().Stoppgrund([a]) is not null);
        Assert.Null(Lauf().OffeneSicht([a], null));
    }

    // Niemand weiss, was gilt. Das Display entscheidet, bestanden ist es damit nicht.
    [Theory]
    [InlineData(Schreibstand.Ungewiss)]
    [InlineData(Schreibstand.Begonnen)]
    public void Unbekanntes_Ergebnis_braucht_einen_Blick(Schreibstand stand)
    {
        var a = Neu(stand, gelesen: null);
        var lauf = Lauf();

        Assert.Equal(a, lauf.OffeneSicht([a], null));
        Assert.Null(lauf.OffeneSicht([a], a.Id)); // läuft gerade
        Assert.Equal(Einzelstand.Offen, lauf.Mit(new Sicht(a.Id, true, Zeit)).Stand(Schwach, [a]));
    }

    [Fact]
    public void Vergleich_gilt_nur_bis_zur_naechsten_Aenderung()
    {
        var a = Neu();
        var ende = Guid.NewGuid();
        var lauf = Lauf().MitEnde(ende, [a]);

        Assert.Equal(ende, lauf.GueltigesEnde([a]));
        Assert.Null(lauf.GueltigesEnde([Neu(), a]));
    }

    [Fact]
    public void Unterschiede_mit_Namen_oder_Registernummer()
    {
        var anfang = new Dictionary<ushort, ushort> { [117] = 9, [178] = 5, [141] = 3, [166] = 12, [167] = 12 };
        var ende = new Dictionary<ushort, ushort> { [117] = 10, [178] = 6, [141] = 3, [166] = 12, [167] = 13 };

        var zeilen = Testlauf.Unterschiede(anfang, ende, Schreibkarte.Eingebettet, id => id == Schwach ? "Low Batt" : "SOC");

        Assert.Equal(["Low Batt (Register 117): am Anfang 9, jetzt 10", "SOC (Register 167): am Anfang 12, jetzt 13",
            "Register 178: am Anfang 5, jetzt 6"], zeilen);
        Assert.Empty(Testlauf.Unterschiede(anfang, anfang, Schreibkarte.Eingebettet, id => id));
        Assert.Contains("nicht gelesen", Assert.Single(Testlauf.Unterschiede(anfang,
            anfang.Where(r => r.Key != 141).ToDictionary(), Schreibkarte.Eingebettet, id => id)));
    }

    [Fact]
    public void Ueberlebt_das_Speichern()
    {
        var a = Neu();
        var lauf = Lauf(Neu()).Mit(new Sicht(a.Id, true, Zeit)).MitEnde(Guid.NewGuid(), [a]);

        Assert.Equivalent(lauf, Testlauf.Lies(lauf.Text()), strict: true);
        Assert.Null(Testlauf.Lies(null));
        Assert.Null(Testlauf.Lies("{kaputt"));
    }
}
