using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Microsoft.Data.Sqlite;
using SkiaSharp;
using UglyToad.PdfPig;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class EinrichtungTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    private EinrichtungModell Einrichtung(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Einrichtung);
        return Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
    }

    private AbschlussModell Abschluss(Anlage anlage)
    {
        _t.Haupt.OeffneAnlage(anlage.Id, ReiterId.Protokoll);
        return Assert.IsType<AbschlussModell>(_t.Haupt.Inhalt);
    }

    private Dictionary<string, string> Ist(Anlage anlage) =>
        _t.Speicher.Istwerte(anlage.Id).ToDictionary(i => i.SollwertId, i => i.Wert);

    private static Feldeingabe Feld(EinrichtungModell m, string name) => m.Aktuell.Felder.Single(f => f.Name == name);

    // Alles bestätigen, offene Werte mit einer erfundenen Zahl.
    private static void BestaetigeBisZumEnde(HauptModell haupt)
    {
        for (var i = 0; haupt.Inhalt is EinrichtungModell m; i++)
        {
            Assert.True(i < 20, m.Aktuell.Fehler);
            foreach (var feld in m.Aktuell.Felder.Where(f => f.IstOffen))
            {
                feld.Eingabe = "20";
            }

            m.Bestaetige();
        }
    }

    [Fact]
    public void Bestaetigen_speichert_sofort()
    {
        var anlage = _t.Lege();
        var m = Einrichtung(anlage);
        m.Bestaetige();
        Assert.Equal("batterie", m.Aktuell.Id);

        m.Bestaetige();

        Assert.Equal(Schrittstand.Erledigt, _t.Speicher.Schritte(anlage.Id)["batterie"]);
        Assert.Equal(new Dictionary<string, string>
        {
            ["sperre"] = "aus",
            ["batterie.typ"] = "Lithium",
            ["batterie.kapazitaet"] = "400",
            ["batterie.ladestrom"] = "240",
            ["batterie.entladestrom"] = "240",
            ["batterie.aktivieren"] = "aus",
        }, Ist(anlage));
        Assert.Empty(_t.Speicher.Entscheidungen(anlage.Id));
        Assert.Equal("netzladung", m.Aktuell.Id);
        Assert.True(m.Zellen[1].Erledigt);
    }

    [Fact]
    public void Weiter_nach_Neustart()
    {
        var anlage = _t.Lege();
        var m = Einrichtung(anlage);
        m.Bestaetige();
        m.Spaeter();
        m.Bestaetige();

        _t.StarteNeu();

        m = Einrichtung(anlage);
        Assert.Equal("batterie-schwach", m.Aktuell.Id);
        m.Zurueck();
        m.Zurueck();
        Assert.Equal("batterie", m.Aktuell.Id);
        Assert.Equal(Schrittstand.Spaeter, _t.Speicher.Schritte(anlage.Id)["batterie"]);

        // Sind nur noch zurückgestellte Schritte da, beginnt es beim ersten davon.
        foreach (var s in m.Zellen)
        {
            _t.Speicher.SetzeSchritt(anlage.Id, s.Id, s.Id == "batterie" ? Schrittstand.Spaeter : Schrittstand.Erledigt);
        }

        _t.StarteNeu();
        Assert.Equal("batterie", Einrichtung(anlage).Aktuell.Id);
    }

    [Fact]
    public void Abweichender_Wert()
    {
        var anlage = _t.Lege(erledigt: 3);
        var m = Einrichtung(anlage);
        var feld = Feld(m, "Low Batt");
        feld.WeicheAbCommand.Execute(null);
        feld.Eingabe = "15,5";

        // Ohne Begründung geht es nicht weiter.
        m.Bestaetige();
        Assert.Equal("batterie-schwach", m.Aktuell.Id);
        Assert.NotNull(feld.BegruendungFehler);
        Assert.Empty(Ist(anlage));
        Assert.Equal("15.5\u00a0%", feld.Anzeigewert);

        feld.Begruendung = " Wunsch des Kunden ";
        m.Bestaetige();

        Assert.Equal("15.5", Ist(anlage)["batterie.schwach"]);
        Assert.Equal(new Entscheidung(anlage.Id, "batterie.schwach", Entscheid.Abgelehnt, "Wunsch des Kunden"),
            _t.Speicher.Entscheidungen(anlage.Id).Single());

        // Zurück auf dem Schritt steht, was gespeichert ist.
        m.Zurueck();
        feld = Feld(m, "Low Batt");
        Assert.True(feld.Abweichend);
        Assert.Equal(("15.5\u00a0%", "Wunsch des Kunden"), (feld.Anzeigewert, feld.Begruendung));
        Assert.Null(m.Ungespeichert);

        // Gilt der Sollwert doch, bleibt die Ablehnung nicht stehen.
        feld.NimmSollwertCommand.Execute(null);
        Assert.Equal(("10\u00a0%", "Zuletzt gespeichert: 15.5\u00a0%"), (feld.Anzeigewert, feld.Zusatz));
        Assert.NotNull(m.Ungespeichert);
        m.Bestaetige();
        Assert.Equal("10", Ist(anlage)["batterie.schwach"]);
        Assert.Equal((Entscheid.Angenommen, ""), _t.Speicher.Entscheidungen(anlage.Id)
            .Select(e => (e.Entscheid, e.Begruendung)).Single());
    }

    // Tippt er als «anderen Wert» den Sollwert, ist es keine Abweichung.
    [Fact]
    public void Gleicher_Wert_ist_keine_Abweichung()
    {
        var anlage = _t.Lege(erledigt: 3);
        var m = Einrichtung(anlage);
        var feld = Feld(m, "Low Batt");
        feld.WeicheAbCommand.Execute(null);
        feld.Eingabe = "10.0 %";

        m.Bestaetige();

        Assert.Equal("10", Ist(anlage)["batterie.schwach"]);
        Assert.Empty(_t.Speicher.Entscheidungen(anlage.Id));
    }

    [Theory]
    [InlineData("batterie", "Max A Charge", "300", "höchstens 240\u00a0A")]
    [InlineData("batterie", "Max A Charge", "viel", "keine gültige Zahl")]
    [InlineData("batterie-schwach", "Low Batt", "-5", "nicht negativ")]
    [InlineData("modbus", "Modbus SN", "00", "zwischen 1 und 247")]
    public void Unmoegliche_Abweichung_wird_abgelehnt(string schritt, string name, string eingabe, string fehler)
    {
        var anlage = _t.Lege();
        var m = Einrichtung(anlage);
        m.Oeffne(schritt);
        var feld = Feld(m, name);
        feld.WeicheAbCommand.Execute(null);
        feld.Eingabe = eingabe;
        feld.Begruendung = "Test";

        m.Bestaetige();

        Assert.Contains(fehler, feld.Fehler);
        Assert.Equal(schritt, m.Aktuell.Id);
        Assert.Empty(Ist(anlage));
    }

    [Fact]
    public void Offener_Sollwert_braucht_Eingabe_oder_Spaeter()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
        var m = Einrichtung(anlage);
        Assert.Equal(["Max A Charge", "Max A Discharge"], m.Aktuell.OffeneFelder.Select(f => f.Name));
        Assert.Equal("offen", Feld(m, "Max A Charge").Anzeigewert);

        m.Bestaetige();
        Assert.Equal("batterie", m.Aktuell.Id);
        Assert.Contains("«Später»", Feld(m, "Max A Charge").Fehler);
        Assert.Empty(Ist(anlage));

        Feld(m, "Max A Charge").Eingabe = "180";
        Assert.NotNull(m.Ungespeichert);
        m.Spaeter();
        Assert.Equal(Schrittstand.Spaeter, _t.Speicher.Schritte(anlage.Id)["batterie"]);
        Assert.Empty(Ist(anlage));

        // Die Eingabe steht noch da, wenn er zurückkommt.
        m.Zurueck();
        Assert.Equal("180", Feld(m, "Max A Charge").Eingabe);
        Feld(m, "Max A Discharge").Eingabe = "200 A";
        m.Bestaetige();

        Assert.Equal(("180", "200"), (Ist(anlage)["batterie.ladestrom"], Ist(anlage)["batterie.entladestrom"]));
        Assert.Null(m.Ungespeichert);
        m.Zurueck();
        Assert.Equal("180\u00a0A", Feld(m, "Max A Charge").Anzeigewert);
    }

    [Fact]
    public void Fehlgeschlagenes_Speichern_bleibt_auf_dem_Schritt()
    {
        var anlage = _t.Lege(erledigt: 3);
        var m = Einrichtung(anlage);
        m.Bestaetige();
        m.Zurueck();
        Feld(m, "Low Batt").WeicheAbCommand.Execute(null);
        Feld(m, "Low Batt").Eingabe = "15";
        Feld(m, "Low Batt").Begruendung = "Test";
        Sql("ALTER TABLE entscheidungen RENAME TO weg");

        m.Bestaetige();

        Assert.StartsWith("Nicht gespeichert: ", m.Aktuell.Fehler);
        Assert.Equal("batterie-schwach", m.Aktuell.Id);
        Assert.NotNull(m.Ungespeichert);
        // Halb gespeichert gilt nicht als erledigt.
        Assert.False(m.Zellen[3].Erledigt);
        Assert.Equal(Schrittstand.Offen, _t.Speicher.Schritte(anlage.Id)["batterie-schwach"]);

        Sql("ALTER TABLE weg RENAME TO entscheidungen");
        m.Bestaetige();
        Assert.Equal(Schrittstand.Erledigt, _t.Speicher.Schritte(anlage.Id)["batterie-schwach"]);
        Assert.Equal("arbeitsmodus", m.Aktuell.Id);
    }

    [Fact]
    public void Geaenderte_Sollwerte_muessen_neu_bestaetigt_werden()
    {
        var anlage = _t.Lege();
        BestaetigeAlle(anlage);
        _t.Oeffne(anlage).WenigerModuleCommand.Execute(null);
        _t.Haupt.Gewaehlt!.WenigerModuleCommand.Execute(null);
        Assert.Contains(Abschluss(anlage).OffenePunkte, p => p.Titel == "Batterie einstellen");

        var m = Einrichtung(anlage);

        Assert.Equal("batterie", m.Aktuell.Id);
        Assert.True(m.Aktuell.Nachpruefen);
        Assert.Equal(("200\u00a0Ah", "Zuletzt gespeichert: 400\u00a0Ah"),
            (Feld(m, "Batt Capacity").Anzeigewert, Feld(m, "Batt Capacity").Zusatz));
        m.Bestaetige();
        Assert.Equal("netzladung", m.Aktuell.Id);
        m.Bestaetige();

        Assert.Null(_t.Oeffne(anlage).Aenderungswarnung);
        Assert.DoesNotContain(Abschluss(anlage).OffenePunkte, p => p.Titel == "Batterie einstellen");
    }

    private void BestaetigeAlle(Anlage anlage)
    {
        Einrichtung(anlage);
        BestaetigeBisZumEnde(_t.Haupt);
    }

    [Theory]
    [InlineData("lv-12", "lv-5", false, 11)]
    [InlineData("lv-12", "lv-5", true, 12)]
    [InlineData("lv-15", "lv-16", false, 11)]
    [InlineData("hv-30", "hv-5", true, 13)]
    public void Alle_Schritte_bis_zum_Protokoll(string modell, string batterie, bool weiterer, int anzahl)
    {
        var anlage = _t.Lege(new Eckdaten(modell, batterie, 4, 9600, null, weiterer, false));
        var m = Einrichtung(anlage);
        Assert.Equal(anzahl, m.Zellen.Count);
        Assert.Equal($"Schritt 1 von {anzahl}", m.Aktuell.Kopf);

        BestaetigeBisZumEnde(_t.Haupt);

        Assert.IsType<AbschlussModell>(_t.Haupt.Inhalt);
        Assert.Equal(anzahl, _t.Speicher.Schritte(anlage.Id).Count(s => s.Value == Schrittstand.Erledigt));
        var felder = m.Zellen.Count > 0 ? _t.Haupt.Gewaehlt!.Schritte.SelectMany(s => s.Felder) : [];
        Assert.All(felder, f => Assert.Contains(f.SollwertId, Ist(anlage).Keys));
    }

    [AvaloniaFact]
    public async Task Foto_bei_Sicherheit()
    {
        var anlage = _t.Lege(erledigt: 7);
        var m = Einrichtung(anlage);
        Assert.Equal(["netzcode", "signalinsel"], _t.Haupt.Gewaehlt!.Schritte
            .Where(s => s.Sicherheitsrelevant).Select(s => s.Id));
        var fenster = _t.Zeige();
        Assert.NotNull(fenster.Finde<Border>("Sicherheit"));

        // Ohne Foto geht es weiter.
        m.Bestaetige();
        Assert.Equal("cosphi", m.Aktuell.Id);
        m.Bestaetige();
        Assert.Equal("signalinsel", m.Aktuell.Id);
        await m.Aktuell.Fotos.Uebernimm([Bild("insel.jpg")]);
        m.Bestaetige();
        m.Bestaetige();

        var abschluss = Assert.IsType<AbschlussModell>(_t.Haupt.Inhalt);
        Assert.Contains(abschluss.OffenePunkte, p => p.Text == "Foto fehlt" && p.Titel.StartsWith("Netzcode"));
        Assert.DoesNotContain(abschluss.OffenePunkte, p => p.Titel.StartsWith("Signalinsel"));
        var pdf = await SpeicherePdf(abschluss);
        Assert.Contains("Foto fehlt: Schritt 8", pdf);
        Assert.DoesNotContain("Foto fehlt: Schritt 10", pdf);
    }

    [AvaloniaFact]
    public async Task Abschluss_zeigt_Offenes()
    {
        var anlage = _t.Lege();
        var m = Einrichtung(anlage);
        m.Bestaetige();
        m.Spaeter();
        BestaetigeBisZumEnde(_t.Haupt);

        var a = Assert.IsType<AbschlussModell>(_t.Haupt.Inhalt);
        Assert.Equal("Noch 3 Punkte offen", a.Titel);
        Assert.Equal(["Batterie einstellen: Auf später verschoben", "Netzcode am Gerät einstellen und prüfen: Foto fehlt",
            "Signalinsel-Modus am Gerät einschalten und prüfen: Foto fehlt"],
            a.OffenePunkte.Select(p => $"{p.Titel}: {p.Text}"));

        // Die Liste steht über Bemerkung und Knopf, das PDF bleibt möglich.
        var fenster = _t.Zeige();
        a.Bemerkung = "Zählerschrank beschriftet";
        var pdf = await SpeicherePdf(a);
        Assert.Contains("Auf später verschoben: Schritt 2", pdf);
        Assert.Contains("Zählerschrank beschriftet", pdf);
        Assert.Contains("Protokoll gespeichert", fenster.Texte());

        a.OffenePunkte[0].Oeffne.Execute(null);
        Assert.Equal("batterie", Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt).Aktuell.Id);
    }

    [Fact]
    public void Bemerkung_ist_sofort_gespeichert()
    {
        var anlage = _t.Lege();
        Abschluss(anlage).Bemerkung = "Sicherung F3 getauscht";
        _t.StarteNeu();
        var a = Abschluss(anlage);
        Assert.Equal("Sicherung F3 getauscht", a.Bemerkung);
        Assert.Null(a.Ungespeichert);

        Sql("ALTER TABLE anlagen RENAME TO weg");
        a.Bemerkung = "neu";
        Assert.StartsWith("Nicht gespeichert: ", a.Bemerkungsfehler);
        Assert.NotNull(a.Ungespeichert);
        Sql("ALTER TABLE weg RENAME TO anlagen");
        a.Bemerkung = "neuer";
        Assert.Null(a.Ungespeichert);
    }

    [AvaloniaFact]
    public async Task Pdf_ersetzt_erst_wenn_es_fertig_ist()
    {
        var anlage = _t.Lege();
        var a = Abschluss(anlage);
        var dialog = new Testdialog { Ziel = Path.Combine(_t.Ordner, "protokoll.pdf") };
        a.Dialog = dialog;
        File.WriteAllText(dialog.Ziel, "alt");

        await a.SpeicherePdfCommand.ExecuteAsync(null);

        Assert.StartsWith("Protokoll_Haus-Beispiel_", dialog.Vorschlag);
        Assert.Equal("%PDF"u8.ToArray(), File.ReadAllBytes(dialog.Ziel)[..4]);
        Assert.Equal([dialog.Ziel], Directory.GetFiles(_t.Ordner, "protokoll.pdf*"));
        await a.OeffnePdfCommand.ExecuteAsync(null);
        Assert.Equal(dialog.Ziel, dialog.Geoeffnet);

        // Abbrechen ist kein Fehler.
        dialog.Ziel = null;
        await a.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.Null(a.PdfFehler);

        // Ein Ort, der nicht geht: Meldung, keine Reste, kein «gespeichert».
        dialog.Ziel = Path.Combine(_t.Ordner, "fehlt", "protokoll.pdf");
        await a.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.StartsWith("Das PDF ist nicht gespeichert", a.PdfFehler);
        Assert.False(a.PdfGespeichert);

        dialog.Ziel = Path.Combine(_t.Ordner, "ordner.pdf");
        Directory.CreateDirectory(dialog.Ziel);
        await a.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.NotNull(a.PdfFehler);
        Assert.Empty(Directory.GetFiles(_t.Ordner, "*.tmp"));
    }

    [AvaloniaFact]
    public async Task Fotos_hinzufuegen_und_loeschen()
    {
        var anlage = _t.Lege();
        var m = Einrichtung(anlage);
        var kaputt = Path.Combine(_t.Ordner, "kaputt.jpg");
        File.WriteAllText(kaputt, "kein Bild");
        m.Dialog = new Testdialog { Fotos = [Bild("a.jpg"), kaputt, Bild("b.png")] };

        await m.WaehleFotosCommand.ExecuteAsync(null);

        var fotos = m.Aktuell.Fotos;
        Assert.Equal("2 Fotos", fotos.Text);
        Assert.StartsWith("kaputt.jpg: ", fotos.Fehler);
        Assert.Equal(["sperre", "sperre"], _t.Haupt.Dienste.Fotos.Fotos(anlage.Id).Select(f => f.SchrittId));
        await Warte(() => fotos.Kacheln.All(k => k.Bild is not null));

        var datei = _t.Haupt.Dienste.Fotos.Pfad(_t.Haupt.Dienste.Fotos.Fotos(anlage.Id)[0]);
        fotos.Kacheln[0].Loesche.Execute(null);
        Assert.True(File.Exists(datei));
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        Assert.False(File.Exists(datei));
        Assert.Equal("1 Foto", fotos.Text);

        // Nach dem Schritt und zurück ist das Foto noch da, beim nächsten Schritt nicht.
        m.Bestaetige();
        Assert.Empty(m.Aktuell.Fotos.Kacheln);
        m.Zurueck();
        Assert.Single(m.Aktuell.Fotos.Kacheln);
    }

    [AvaloniaFact]
    public async Task Foto_hierher_ziehen()
    {
        var anlage = _t.Lege();
        var m = Einrichtung(anlage);
        var fenster = _t.Zeige();
        var datei = await fenster.StorageProvider.TryGetFileFromPathAsync(Bild("a.jpg"));
        Assert.NotNull(datei);
        using var daten = new DataTransfer();
        daten.Add(DataTransferItem.CreateFile(datei));

        fenster.DragDrop(new Point(700, 500), RawDragEventType.DragEnter, daten, DragDropEffects.Copy, RawInputModifiers.None);
        fenster.DragDrop(new Point(700, 500), RawDragEventType.DragOver, daten, DragDropEffects.Copy, RawInputModifiers.None);
        fenster.DragDrop(new Point(700, 500), RawDragEventType.Drop, daten, DragDropEffects.Copy, RawInputModifiers.None);

        await Warte(() => m.Aktuell.Fotos.Kacheln.Count == 1);
    }

    [AvaloniaFact]
    public void Doppelklick_bestaetigt_nur_einen_Schritt()
    {
        var anlage = _t.Lege();
        Einrichtung(anlage);
        var fenster = _t.Zeige(1360, 1400);
        var knopf = fenster.Finde<Button>("Bestaetigen");
        var mitte = knopf.TranslatePoint(new Point(knopf.Bounds.Width / 2, knopf.Bounds.Height / 2), fenster)!.Value;

        for (var i = 0; i < 2; i++)
        {
            fenster.MouseDown(mitte, MouseButton.Left);
            fenster.MouseUp(mitte, MouseButton.Left);
        }

        Assert.Equal(["sperre"], _t.Speicher.Schritte(anlage.Id).Keys);
    }

    [AvaloniaFact]
    public void Jede_Zelle_fuehrt_zu_ihrem_Schritt()
    {
        var anlage = _t.Lege(erledigt: 5);
        var m = Einrichtung(anlage);
        var fenster = _t.Zeige();
        var zellen = fenster.Sichtbar<Button>().Where(b => b.Classes.Contains("schrittzelle")).ToList();
        Assert.Equal(11, zellen.Count);
        Assert.Equal("Schritt 1, Sperre aufheben, erledigt", AutomationProperties.GetName(zellen[0]));

        zellen[9].Command!.Execute(null);
        Testumgebung.Ruhe();

        Assert.Equal("signalinsel", m.Aktuell.Id);
        Assert.Contains("Signalinsel-Modus am Gerät einschalten und prüfen", fenster.Texte());
        Assert.Contains("Menüname noch nicht am Gerät bestätigt", fenster.Texte());
    }

    [AvaloniaTheory]
    [InlineData("einrichtung")]
    [InlineData("protokoll")]
    public void Kleiner_Bildschirm(string reiter)
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
        _t.Haupt.OeffneAnlage(anlage.Id, reiter);

        AnlageAnsichtTests.PruefeErreichbar(_t.Zeige(1024, 640));
    }

    private void Sql(string sql)
    {
        using var verbindung = new SqliteConnection($"Data Source={_t.Pfad};Pooling=False");
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = sql;
        befehl.ExecuteNonQuery();
    }

    private string Bild(string name) => Testbild.Schreibe(_t.Ordner, name, SKColors.SteelBlue);

    private async Task<string> SpeicherePdf(AbschlussModell a)
    {
        var ziel = Path.Combine(_t.Ordner, "aus-der-app.pdf");
        a.Dialog = new Testdialog { Ziel = ziel };
        await a.SpeicherePdfCommand.ExecuteAsync(null);
        Assert.Null(a.PdfFehler);
        Testumgebung.Ruhe();
        if (Environment.GetEnvironmentVariable("WR_BILDER") is { Length: > 0 } ordner)
        {
            Directory.CreateDirectory(ordner);
            File.Copy(ziel, Path.Combine(ordner, "aus-der-app.pdf"), overwrite: true);
        }

        using var pdf = PdfDocument.Open(File.ReadAllBytes(ziel));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
    }

    internal static async Task Warte(Func<bool> bis)
    {
        for (var i = 0; i < 500 && !bis(); i++)
        {
            Testumgebung.Ruhe();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(bis());
    }
}

public sealed class Testdialog : IDateidialog
{
    public IReadOnlyList<string> Fotos { get; init; } = [];

    public string? Ziel { get; set; }

    public string? Vorschlag { get; private set; }

    public string? Geoeffnet { get; private set; }

    public Task<IReadOnlyList<string>> WaehleFotos() => Task.FromResult(Fotos);

    public Task<string?> WaehlePdfZiel(string dateiname)
    {
        Vorschlag = dateiname;
        return Task.FromResult(Ziel);
    }

    public Task<bool> Oeffne(string pfad)
    {
        Geoeffnet = pfad;
        return Task.FromResult(true);
    }
}

// Erfundene Bilder, nur Farbflächen.
public static class Testbild
{
    public static string Schreibe(string ordner, string name, SKColor farbe, int breite = 400, int hoehe = 300)
    {
        using var bild = new SKBitmap(breite, hoehe);
        bild.Erase(farbe);
        using var daten = bild.Encode(
            name.EndsWith(".png", StringComparison.Ordinal) ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 90);
        var pfad = Path.Combine(ordner, name);
        File.WriteAllBytes(pfad, daten.ToArray());
        return pfad;
    }
}
