using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using SkiaSharp;
using UglyToad.PdfPig;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

public sealed class TypenschildTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    private string Bild(string name, SKColor farbe) => Testbild.Schreibe(_t.Ordner, name, farbe);

    private async Task Fotografiere(AnlageModell m)
    {
        _t.Haupt.Dialoge = new Testdialoge { Fotos = [Bild("wr.jpg", SKColors.SteelBlue)] };
        await m.FotosWechselrichter.WaehleCommand.ExecuteAsync(null);
        _t.Haupt.Dialoge = new Testdialoge { Fotos = [Bild("bat.jpg", SKColors.DarkSeaGreen)] };
        await m.FotosBatterie.WaehleCommand.ExecuteAsync(null);
    }

    [AvaloniaFact]
    public async Task Bezeichnung_und_Fotos_bleiben_und_stehen_im_Pdf()
    {
        var anlage = _t.Lege();
        var m = _t.Oeffne(anlage);
        var fenster = _t.Zeige();
        Assert.Contains("Seriennummer beim Fotografieren abdecken, wenn du das Bild weitergibst.", fenster.Texte());
        fenster.Sichtbar<TextBox>().Single(b => AutomationProperties.GetName(b) == "Bezeichnung auf dem Typenschild der Batterie")
            .Text = "MUSTER-LV 5.1";
        await Fotografiere(m);
        _t.StarteNeu();

        m = _t.Oeffne(anlage);
        Assert.Equal("MUSTER-LV 5.1", m.Batterietyp);
        Assert.Equal((1, 1), (m.FotosWechselrichter.Kacheln.Count, m.FotosBatterie.Kacheln.Count));

        // Die Schritte bleiben, wie sie sind: kein zusätzlicher und keiner mit Foto.
        _t.Haupt.OeffneReiter(ReiterId.Protokoll);
        var a = Assert.IsType<AbschlussModell>(_t.Haupt.Inhalt);
        Assert.Equal(11, a.Zeilen.Count);
        Assert.Equal(2, a.OffenePunkte.Count(p => p.Text.EndsWith("Foto fehlt")));
        var text = await Pdf(a);
        Assert.Contains("MUSTER-LV 5.1", text);
        Assert.Contains("Typenschild Wechselrichter", text);
        Assert.Contains("Typenschild Batterie", text);
        Assert.DoesNotContain("Weiteres Foto", text);
    }

    // Beim Wechsel auf andere Reiter bleiben die Fotos geladen, die Seite kommt ja wieder.
    [AvaloniaFact]
    public async Task Fotos_ueberleben_den_Reiterwechsel()
    {
        var anlage = _t.Lege();
        var m = _t.Oeffne(anlage);
        await Fotografiere(m);
        await EinrichtungTests.Warte(() => m.FotosBatterie.Kacheln[0].Bild is not null);
        _t.Zeige();

        _t.Haupt.OeffneReiter(ReiterId.Einrichtung);
        _t.Haupt.OeffneReiter(ReiterId.Anlage);
        Testumgebung.Ruhe();
        Assert.NotNull(m.FotosBatterie.Kacheln[0].Bild);

        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.Null(m.FotosBatterie.Kacheln[0].Bild);
    }

    [AvaloniaFact]
    public async Task Foto_unterwegs_beim_Verlassen_fragt_nach_und_meldet_Fehler()
    {
        // Die Kopie wartet, bis die Seite verlassen ist. Sonst ist sie auf einem schnellen Rechner vorher fertig.
        using var weiter = new ManualResetEventSlim();
        _t.Haupt.Dienste.Fotos.VorDemEintrag = _ =>
        {
            weiter.Wait(TimeSpan.FromSeconds(30));
            throw new IOException("Kein Platz");
        };
        var m = _t.Oeffne(_t.Lege());
        var kopie = m.FotosBatterie.Uebernimm([Bild("voll.jpg", SKColors.SteelBlue)]);
        Assert.NotNull(m.Ungespeichert);
        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);

        weiter.Set();
        await kopie;

        Assert.Contains("voll.jpg", _t.Haupt.Meldung);
    }

    // Ein neues Typenschild gilt als Änderung seit dem Backup.
    [AvaloniaFact]
    public async Task Backup_bemerkt_Typenschild_und_Foto()
    {
        var ziel = Directory.CreateDirectory(Path.Combine(_t.Ordner, "Stick")).FullName;
        var backup = _t.Haupt.Backup;
        backup.MerkePasswort(SicherungAnsichtTests.Passwort);
        backup.SetzeZielordner(ziel);
        var m = _t.Oeffne(_t.Lege());
        await backup.Sichere();
        await SicherungAnsichtTests.Warte(() => backup.Daten == Datenlage.Aktuell);

        m.Batterietyp = "MUSTER";
        m.UebernimmEingaben();
        backup.VergleicheDaten();
        await SicherungAnsichtTests.Warte(() => backup.Daten == Datenlage.Geaendert);

        await backup.Sichere();
        await SicherungAnsichtTests.Warte(() => backup.Daten == Datenlage.Aktuell);
        await Fotografiere(m);
        backup.VergleicheDaten();
        await SicherungAnsichtTests.Warte(() => backup.Daten == Datenlage.Geaendert);
    }

    private async Task<string> Pdf(AbschlussModell a)
    {
        var ziel = Path.Combine(_t.Ordner, "typenschild.pdf");
        _t.Haupt.Dialoge = new Testdialoge { Pdf = ziel };
        await a.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.Null(a.PdfFehler);
        if (Environment.GetEnvironmentVariable("WR_BILDER") is { Length: > 0 } ordner)
        {
            Directory.CreateDirectory(ordner);
            File.Copy(ziel, Path.Combine(ordner, "typenschild.pdf"), overwrite: true);
        }

        using var pdf = PdfDocument.Open(File.ReadAllBytes(ziel));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
    }
}
