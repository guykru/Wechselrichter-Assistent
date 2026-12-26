using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;

namespace WrAssistent.App.Tests;

public sealed class DatenschutzTests
{
    [Theory]
    [InlineData(1, Plattenschutz.Geschuetzt)]
    [InlineData(2, Plattenschutz.NichtVerschluesselt)]
    [InlineData(3, Plattenschutz.WirdVerschluesselt)]
    [InlineData(4, Plattenschutz.NichtVerschluesselt)]
    [InlineData(5, Plattenschutz.Ausgesetzt)]
    [InlineData(8, Plattenschutz.Ausgesetzt)]
    [InlineData(0, Plattenschutz.Unbekannt)]
    [InlineData(6, Plattenschutz.Unbekannt)]
    [InlineData(7, Plattenschutz.Unbekannt)]
    [InlineData(null, Plattenschutz.Unbekannt)]
    public void Nur_ein_sicherer_Wert_gilt_als_geschuetzt(int? wert, Plattenschutz erwartet)
    {
        Assert.Equal(erwartet, Festplattenschutz.Deute(wert));
        Assert.Equal(Plattenschutz.Unbekannt, Festplattenschutz.Deute(wert?.ToString()));
    }

    [AvaloniaTheory]
    [InlineData(Plattenschutz.Geschuetzt, "Kundendaten sind geschützt", "Verschlüsselt", false)]
    [InlineData(Plattenschutz.NichtVerschluesselt, "Die Festplatte ist nicht verschlüsselt", "Nicht verschlüsselt", true)]
    [InlineData(Plattenschutz.Ausgesetzt, "Der Schutz der Festplatte ist nicht aktiv", "Schutz nicht aktiv", true)]
    [InlineData(Plattenschutz.WirdVerschluesselt, "Windows verschlüsselt die Festplatte gerade", "Wird verschlüsselt", false)]
    [InlineData(Plattenschutz.Unbekannt, "Unklar, ob die Festplatte verschlüsselt ist", "Unbekannt", false)]
    public async Task Seite_und_Mahnung_nennen_den_Zustand(Plattenschutz schutz, string titel, string zeile, bool mahnt)
    {
        using var t = new Testumgebung(schutz: new Testschutz(schutz));
        t.Lege();
        t.StarteNeu();
        await t.Haupt.Schutz.Pruefe();
        var fenster = t.Zeige();

        Assert.Equal(mahnt, fenster.Sichtbar<Border>().Any(b => b.Name == "Schutzmahnung"));
        t.Haupt.OeffneBereich(BereichId.Datenschutz);
        await t.Haupt.Schutz.Pruefe();
        Testumgebung.Ruhe();

        Assert.Contains(titel, fenster.Texte());
        Assert.Contains(zeile, fenster.Texte());
        // Behauptet wird der Schutz nur, wenn er sicher ist.
        Assert.DoesNotContain(fenster.Texte(), x => x.StartsWith("Windows verschlüsselt die ganze", StringComparison.Ordinal));
        Assert.Equal(schutz != Plattenschutz.Geschuetzt,
            fenster.Sichtbar<Button>().Any(k => k.Content as string == "Windows-Einstellungen öffnen"));
    }

    [Fact]
    public async Task Knopf_oeffnet_die_Geraeteverschluesselung()
    {
        using var t = new Testumgebung();
        var dialoge = new Testdialoge();
        t.Haupt.Dialoge = dialoge;
        t.Haupt.OeffneBereich(BereichId.Datenschutz);
        var m = Assert.IsType<DatenschutzModell>(t.Haupt.Inhalt);

        await m.EinstellungenOeffnenCommand.ExecuteAsync(null);

        Assert.Equal("ms-settings:deviceencryption", dialoge.Geoeffnet);
        Assert.Null(m.Fehler);
    }

    [Fact]
    public void Alte_Kopien_werden_genannt_und_auf_Wunsch_geloescht()
    {
        using var t = new Testumgebung();
        var ordner = Directory.CreateDirectory(Path.Combine(t.Ordner, "vor-umstellung")).FullName;
        File.WriteAllText(Path.Combine(ordner, "stand-4_2026-12-26_120000.db"), "alt");
        t.Haupt.OeffneBereich(BereichId.Datenschutz);
        var m = Assert.IsType<DatenschutzModell>(t.Haupt.Inhalt);
        Assert.Equal("1 Kopie", m.KopienStand);
        Assert.Contains("26.12.2026", m.KopienText);

        m.KopienLoeschenCommand.Execute(null);
        Assert.Single(Directory.GetFiles(ordner));
        t.Haupt.Rueckfrage!.Ja.Execute(null);

        Assert.Empty(Directory.GetFiles(ordner));
        Assert.False(m.HatKopien);
        Assert.Equal("Keine", m.KopienStand);
    }

    [Fact]
    public void Ohne_Backup_heisst_es_nicht_verschluesselt()
    {
        using var t = new Testumgebung();
        t.Haupt.OeffneBereich(BereichId.Datenschutz);

        Assert.Equal("Noch nicht eingerichtet", Assert.IsType<DatenschutzModell>(t.Haupt.Inhalt).BackupStand);
    }
}
