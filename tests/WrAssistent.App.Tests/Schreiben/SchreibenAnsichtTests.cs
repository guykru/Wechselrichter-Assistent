using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.Schreiben;
using WrAssistent.Attrappe;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen.Tests;

namespace WrAssistent.App.Tests.Schreiben;

// «Werte schreiben» mit echtem Fenster gegen ein nachgebautes Gerät.
public sealed class SchreibenAnsichtTests
{
    [AvaloniaTheory]
    [InlineData(1360, 900)]
    [InlineData(1024, 640)]
    public async Task Vom_Auslesen_bis_zum_ungewissen_Ergebnis(int breite, int hoehe)
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.Lv15());
        geraet.Register[117] = 9;
        geraet.Register[108] = 60;
        geraet.Register[145] = 0;
        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang(modbus: geraet));
        var anlage = SchreibenModellTests.Lege(t);
        t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "batterie.ladestrom", "180", t.Haupt.Dienste.Jetzt));
        t.Oeffne(anlage);
        t.Haupt.OeffneReiter("schreiben");
        var fenster = t.Zeige(breite, hoehe);
        var modell = (SchreibenModell)t.Haupt.Inhalt!;
        LeseansichtenTests.Halte(fenster, "schreiben-anfang");

        fenster.Finde<Button>("Auslesen").Command!.Execute(null);
        await LeseansichtenTests.Bis(() => modell.HatZeilen && !modell.Laeuft);
        Testumgebung.Ruhe();
        LeseansichtenTests.Halte(fenster, "schreiben-beginnen");
        fenster.Finde<Button>("Beginnen").Command!.Execute(null);
        Testumgebung.Ruhe();
        fenster.Finde<Button>("Ja").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Equal(3, fenster.Sichtbar<Button>().Count(b => b.Content as string == "Schreiben"));
        LeseansichtenTests.Halte(fenster, "schreiben-werte");

        modell.Zeilen.Single(z => z.SollwertId == "batterie.ladestrom").Schreibe.Execute(null);
        Testumgebung.Ruhe();
        LeseansichtenTests.Halte(fenster, "schreiben-frage");
        fenster.Finde<Button>("Ja").Command!.Execute(null);
        await modell.Lauf;
        Testumgebung.Ruhe();
        Assert.Contains("Ohne Backup schreiben?", fenster.Texte());
        fenster.Finde<Button>("Ja").Command!.Execute(null);
        await modell.Lauf;
        await LeseansichtenTests.Bis(() => modell.ErgebnisIstGut);
        Assert.Contains("Alten Wert zurückschreiben", fenster.Sichtbar<Button>().Select(b => b.Content as string));
        LeseansichtenTests.Halte(fenster, "schreiben-geschrieben");
        fenster.Finde<Button>("DisplayJa").Command!.Execute(null);
        Testumgebung.Ruhe();
        LeseansichtenTests.Halte(fenster, "schreiben-naechster");

        geraet.Sende = antwort => geraet.Anfragen.Count(a => a[0] == 0x10) > 1 ? [] : [antwort];
        modell.Zeilen.Single(z => z.SollwertId == "batterie.schwach").Schreibe.Execute(null);
        Testumgebung.Ruhe();
        fenster.Finde<Button>("Ja").Command!.Execute(null);
        await modell.Lauf;
        Testumgebung.Ruhe();
        Assert.Contains("Lies das Gerät neu aus, bevor du weitere Werte schreibst.", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "schreiben-ungewiss");

        fenster.Finde<Button>("DisplayNein").Command!.Execute(null);
        Testumgebung.Ruhe();
        fenster.Finde<Button>("Ja").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("Schreibtest gestoppt", fenster.Texte());
        LeseansichtenTests.Halte(fenster, "schreiben-gestoppt");
    }

    [AvaloniaFact]
    public async Task Gesperrtes_Geraet()
    {
        await using var geraet = new DeyeAttrappe(false, Beispiel.Lv15());
        geraet.Register[7] = 0x3032;
        using var t = new Testumgebung(zugang: AuslesenModellTests.Zugang(modbus: geraet));
        t.Oeffne(SchreibenModellTests.Lege(t));
        t.Haupt.OeffneReiter("schreiben");
        var fenster = t.Zeige();
        var modell = (SchreibenModell)t.Haupt.Inhalt!;

        await modell.AuslesenCommand.ExecuteAsync(null);
        Testumgebung.Ruhe();

        Assert.Contains("An diesem Gerät schreibt die App nichts", fenster.Texte());
        Assert.DoesNotContain(fenster.Sichtbar<Button>(), b => b.Content as string == "Schreiben");
        LeseansichtenTests.Halte(fenster, "schreiben-gesperrt");
    }

    [AvaloniaFact]
    public void Ohne_Geraet()
    {
        using var t = new Testumgebung();
        t.Oeffne(t.Lege(SchreibenModellTests.Fuenfzehn));
        t.Haupt.OeffneReiter("schreiben");

        Assert.Contains("Zuerst das Gerät suchen", t.Zeige().Texte());
    }
}
