using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

// Erinnerungen auf der Kundenseite und was davon auf der Startseite fällig ist. Die Testuhr steht auf dem 15.06.2026.
public sealed class ErinnerungenTests : IDisposable
{
    private readonly Testuhr _uhr = new();
    private readonly Testumgebung _t;

    public ErinnerungenTests() => _t = new Testumgebung(uhr: _uhr);

    public void Dispose() => _t.Dispose();

    private HauptModell Haupt => _t.Haupt;

    private ErinnerungSpeicher Speicher => Haupt.Dienste.Erinnerungen;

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

    // ---- Kundenseite ----

    [Fact]
    public void Eine_Erinnerung_merken()
    {
        var kunde = _t.LegeKunde();
        var liste = Seite(kunde).Erinnerungen;
        Assert.Empty(liste.Offene);
        Assert.False(liste.HatOffene);

        liste.Datum = "12.3.2027";
        liste.Text = " Jahreskontrolle ";
        liste.MerkeCommand.Execute(null);

        var zeile = Assert.Single(liste.Offene);
        Assert.Equal(("12.03.2027", "Jahreskontrolle", false), (zeile.Datum, zeile.Text, zeile.IstFaellig));
        Assert.True(liste.HatOffene);
        Assert.Equal(("", "", null), (liste.Datum, liste.Text, liste.Fehler));
        Assert.Equal(new DateOnly(2027, 3, 12), Speicher.Offene().Single().Faellig);
    }

    [Theory]
    [InlineData("", "Kontrolle", "Schreibe den Tag so: 26.12.2026.")]
    [InlineData("31.02.2027", "Kontrolle", "Schreibe den Tag so: 26.12.2026.")]
    [InlineData("14.06.2026", "Kontrolle", "Dieser Tag ist schon vorbei.")]
    [InlineData("12.03.2027", "  ", "Schreibe kurz, woran du denken willst.")]
    public void Ohne_gueltigen_Tag_und_Text_wird_nichts_gemerkt(string datum, string text, string fehler)
    {
        var liste = Seite(_t.LegeKunde()).Erinnerungen;
        liste.Datum = datum;
        liste.Text = text;

        liste.MerkeCommand.Execute(null);

        Assert.Equal(fehler, liste.Fehler);
        Assert.Empty(Speicher.Offene());
        Assert.Equal((datum, text), (liste.Datum, liste.Text));
    }

    [Fact]
    public void Heute_ist_als_Tag_erlaubt_und_gleich_faellig()
    {
        var liste = Seite(_t.LegeKunde()).Erinnerungen;
        liste.Datum = "15.06.2026";
        liste.Text = "Anrufen";

        liste.MerkeCommand.Execute(null);

        Assert.True(Assert.Single(liste.Offene).IstFaellig);
    }

    [Fact]
    public void Die_Knoepfe_setzen_den_Tag_in_einem_Monat_und_in_einem_Jahr()
    {
        var liste = Seite(_t.LegeKunde()).Erinnerungen;

        liste.InEinemMonatCommand.Execute(null);
        Assert.Equal("15.07.2026", liste.Datum);

        liste.InEinemJahrCommand.Execute(null);
        Assert.Equal("15.06.2027", liste.Datum);
    }

    [Fact]
    public void Ein_getippter_Text_gilt_als_ungespeichert_bis_er_gemerkt_ist()
    {
        var seite = Seite(_t.LegeKunde());
        seite.Erinnerungen.Text = "Kontrolle";

        Assert.Equal("Die Erinnerung ist noch nicht gespeichert.", seite.Ungespeichert);

        seite.Erinnerungen.Datum = "12.03.2027";
        seite.Erinnerungen.MerkeCommand.Execute(null);

        Assert.Null(seite.Ungespeichert);
    }

    [Fact]
    public void Erledigt_wandert_von_den_offenen_in_den_Verlauf()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 1), "Netzladestrom erhöhen");
        var seite = Seite(kunde);
        Assert.True(Assert.Single(seite.Erinnerungen.Offene).IstFaellig);
        Assert.Empty(seite.Verlauf);

        seite.Erinnerungen.Offene[0].Erledige.Execute(null);

        Assert.Empty(seite.Erinnerungen.Offene);
        var eintrag = Assert.Single(seite.Verlauf);
        Assert.Equal(("15.06.2026", "Erinnerung erledigt", "Netzladestrom erhöhen"),
            (eintrag.Datum, eintrag.Titel, eintrag.Text));
        Assert.Empty(Speicher.Offene());
    }

    [Fact]
    public void Eine_offene_Erinnerung_laesst_sich_nach_Rueckfrage_loeschen()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2027, 3, 12), "Kontrolle");
        var seite = Seite(kunde);

        seite.Erinnerungen.Offene[0].Loesche!.Execute(null);
        Assert.Single(Speicher.Offene());
        Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Empty(seite.Erinnerungen.Offene);
        Assert.Empty(seite.Verlauf);
        Assert.Empty(Speicher.Kunde(kunde.Id));
    }

    [Fact]
    public void Eine_erledigte_laesst_sich_im_Verlauf_loeschen()
    {
        var kunde = _t.LegeKunde();
        var erinnerung = Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 1), "Kontrolle");
        Speicher.Erledige(erinnerung.Id, Haupt.Dienste.Jetzt);
        var seite = Seite(kunde);

        Assert.Single(seite.Verlauf).Loesche!.Execute(null);
        Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Empty(seite.Verlauf);
        Assert.Empty(Speicher.Kunde(kunde.Id));
    }

    // ---- Startseite ----

    [Fact]
    public void Start_zeigt_nur_was_heute_oder_frueher_faellig_ist()
    {
        var kunde = _t.LegeKunde();
        var anderer = _t.LegeKunde("Muster Holzbau", "");
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 15), "heute");
        Speicher.Merke(anderer.Id, new DateOnly(2026, 5, 2), "überfällig");
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 16), "morgen");

        var start = Start();

        Assert.True(start.HatFaellige);
        Assert.Equal([("02.05.2026", "Muster Holzbau", "überfällig"), ("15.06.2026", "Familie Beispiel", "heute")],
            start.Faellige.Select(z => (z.Datum, z.Kunde, z.Text)));
    }

    [Fact]
    public void Start_ohne_faellige_zeigt_keinen_Abschnitt()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 16), "morgen");

        Assert.False(Start().HatFaellige);
    }

    [Fact]
    public void Am_naechsten_Tag_ist_die_Erinnerung_faellig()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 16), "morgen");
        _uhr.Vor(TimeSpan.FromDays(1));

        Assert.Equal("morgen", Assert.Single(Start().Faellige).Text);
    }

    [Fact]
    public void Erledigen_auf_der_Startseite_nimmt_die_Zeile_weg()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 1), "Kontrolle");
        var start = Start();

        start.Faellige[0].Erledige.Execute(null);

        Assert.Empty(start.Faellige);
        Assert.False(start.HatFaellige);
        Assert.Equal(Haupt.Dienste.Jetzt, Speicher.Kunde(kunde.Id).Single().Erledigt);
    }

    [Fact]
    public void Der_Kundenname_auf_der_Startseite_oeffnet_den_Kunden()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 1), "Kontrolle");

        Start().Faellige[0].OeffneKunde!.Execute(null);

        Assert.Equal(kunde.Id, Assert.IsType<KundeModell>(Haupt.Inhalt).Id);
    }

    // ---- Im Fenster ----

    [AvaloniaFact]
    public void Die_Startseite_zeigt_faellige_Erinnerungen()
    {
        var kunde = _t.LegeKunde();
        _t.Lege(kunde: kunde);
        Speicher.Merke(kunde.Id, new DateOnly(2026, 6, 1), "Netzladestrom erhöhen");
        Start();

        var texte = _t.Zeige().Texte();

        Assert.Contains("Fällig", texte);
        Assert.Contains("Netzladestrom erhöhen", texte);
        Assert.Contains("01.06.2026", texte);
    }

    [AvaloniaFact]
    public void Die_Kundenseite_zeigt_offene_Erinnerungen_und_das_Feld_fuer_neue()
    {
        var kunde = _t.LegeKunde();
        Speicher.Merke(kunde.Id, new DateOnly(2027, 3, 12), "Jahreskontrolle");
        Seite(kunde);

        var fenster = _t.Zeige();

        Assert.Contains("Erinnerungen", fenster.Texte());
        Assert.Contains("Jahreskontrolle", fenster.Texte());
        Assert.Contains("12.03.2027", fenster.Texte());
        fenster.Knopf("Erinnerung merken");
    }
}
