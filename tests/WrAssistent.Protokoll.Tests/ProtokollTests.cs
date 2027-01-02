using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using SkiaSharp;
using UglyToad.PdfPig;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.Protokoll.Tests;

// PDFsharp teilt sich Schriften zwischen allen Dokumenten. Die Klassen mit PDF laufen darum nacheinander.
[Collection("Pdf")]
public sealed class ProtokollTests : IDisposable
{
    private static readonly DeyeModul Modul = new();

    private static readonly DateTimeOffset Zeit = new(2026, 12, 26, 14, 5, 0, TimeSpan.FromHours(1));

    private readonly string _ordner = Directory.CreateTempSubdirectory("protokoll-").FullName;

    public void Dispose() => Directory.Delete(_ordner, recursive: true);

    private static ProtokollDaten Daten(string modell = "lv-12", int module = 4, string name = "Haus Muster",
        Berichtsart art = Berichtsart.Einrichtung, decimal? cosPhi = 0.92m)
    {
        var eck = new Eckdaten(modell, "lv-5", module, 9800, cosPhi, false, false);
        var anlage = new Anlage(Guid.NewGuid(), name, "Musterdorf", Anlagenart.Neu, eck,
            "SUN-12K", "SN-0000-TEST", "1.2.3", Zeit);
        return new ProtokollDaten(art, anlage, Satz(eck, art), [], [], [], Zeit,
            [.. Modul.Schritte(eck).Select(s => new SchrittMitStand(s, Schrittstand.Erledigt))],
            "", [], [], Modul.Modelle.FirstOrDefault(m => m.Id == modell),
            Modul.Batterien.First(b => b.Id == "lv-5"), []);
    }

    private static Sollwertsatz Satz(Eckdaten eck, Berichtsart art) =>
        art == Berichtsart.Einrichtung ? Modul.Berechne(eck).FuerEinrichtung() : Modul.Berechne(eck);

    private static Istwert Ist(ProtokollDaten d, string id, string wert, Herkunft herkunft = Herkunft.Abgetippt) =>
        new(d.Anlage.Id, id, wert, Zeit, herkunft);

    private static byte[] Pdf(ProtokollDaten daten)
    {
        var ziel = new MemoryStream();
        new ProtokollErsteller().Schreibe(daten, ziel);
        return ziel.ToArray();
    }

    // Alle Wörter aller Seiten mit einfachem Leerzeichen, so stören Zeilenumbrüche nicht.
    private static string Text(ProtokollDaten daten)
    {
        using var pdf = PdfDocument.Open(Pdf(daten));
        return string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));
    }

    private static int Anzahl(string text, string gesucht) => text.Split(gesucht).Length - 1;

    private (Foto, FotoDatei) Foto(ProtokollDaten d, string schrittId, int breite = 400, int hoehe = 300)
    {
        using var bild = new SKBitmap(breite, hoehe);
        bild.Erase(SKColors.SteelBlue);
        using var daten = bild.Encode(SKEncodedImageFormat.Jpeg, 90);
        var bytes = daten.ToArray();
        var id = Guid.NewGuid();
        var pfad = Path.Combine(_ordner, id.ToString("N") + ".jpg");
        File.WriteAllBytes(pfad, bytes);
        return (new Foto(id, d.Anlage.Id, schrittId, Path.GetFileName(pfad),
            Convert.ToHexStringLower(SHA256.HashData(bytes))), new FotoDatei(id, pfad));
    }

    [Fact]
    public void Inhalt()
    {
        var d = Daten();
        d = d with { Ist = [Ist(d, "batterie.ladestrom", "240")] };

        var text = Text(d);

        Assert.Contains("240 A", text);
        Assert.Contains("Antwort 4", text);
        Assert.Contains("Deye empfiehlt 0.5 C", text);
        Assert.Contains("Regelversion 1.2", text);
        Assert.Contains("26.12.2026, 14:05", text);
        Assert.Contains("SN-0000-TEST", text);
        Assert.Contains("SUN-12K", text);
        Assert.Contains("1.2.3", text);
        Assert.Contains("PDF S. 2", text);
        Assert.Contains("Max A Charge", text);
        Assert.Contains("abgetippt", text);
    }

    [Fact]
    public void Typenschilder_stehen_vor_den_Schritten()
    {
        var d = Daten();
        var schritt = Foto(d, "sperre");
        var batterie = Foto(d, Typenschild.Batterie);
        var geraet = Foto(d, Typenschild.Wechselrichter);
        d = d with
        {
            Anlage = d.Anlage with { Batterietyp = "MUSTER-LV" },
            Fotos = [schritt.Item1, batterie.Item1, geraet.Item1],
            FotoDateien = [schritt.Item2, batterie.Item2, geraet.Item2],
        };

        var text = Text(d);

        Assert.Contains("Batterie, Typenschild MUSTER-LV", text);
        int[] orte =
        [
            text.IndexOf("Typenschild Wechselrichter", StringComparison.Ordinal),
            text.IndexOf("Typenschild Batterie", StringComparison.Ordinal),
            text.LastIndexOf("Sperre aufheben", StringComparison.Ordinal),
        ];
        Assert.True(orte[0] > 0);
        Assert.Equal(orte.Order(), orte);
        Assert.DoesNotContain("Weiteres Foto", text);
        Assert.DoesNotContain(Modul.Modelle.SelectMany(m => Modul.Schritte(d.Anlage.Eckdaten with { ModellId = m.Id })),
            s => Typenschild.Name(s.Id) is not null);
    }

    private static Aenderung Aenderung(ProtokollDaten d, string name, Schreibstand stand, string gelesen = "",
        int minute = 0, RegelStatus status = RegelStatus.Bestaetigt, string hinweis = "") => new(Guid.NewGuid(),
        d.Anlage.Id, Guid.NewGuid(), "batterie.schwach", name, status, 117, [9], [10], null, "9 %", "10 %", gelesen, stand,
        hinweis, Zeit.AddMinutes(minute), stand == Schreibstand.Begonnen ? null : Zeit, null);

    [Theory]
    [InlineData(Berichtsart.Einrichtung)]
    [InlineData(Berichtsart.Pruefung)]
    public void Aenderungen_im_Bericht(Berichtsart art)
    {
        var d = Daten(art: art);
        d = d with
        {
            // Aus dem Änderungsbuch kommt das Neuste zuerst.
            Aenderungen =
            [
                Aenderung(d, "Unterbrochen", Schreibstand.Begonnen, minute: 5),
                Aenderung(d, "Verloren", Schreibstand.Ungewiss, minute: 4),
                Aenderung(d, "Verweigert", Schreibstand.Abgelehnt, "9 %", 3, hinweis: "Fehler 4"),
                Aenderung(d, "Ignoriert", Schreibstand.NichtUebernommen, "8 %", 2),
                Aenderung(d, "Gelungen", Schreibstand.Bestaetigt, "10 %", 1),
            ],
        };

        var text = Text(d);

        Assert.Contains("Änderungen am Gerät", text);
        var abschnitt = text[text.IndexOf("Änderungen am Gerät", StringComparison.Ordinal)..];
        Assert.Contains("Einstellung Vorher Neu Zurückgelesen Ergebnis", abschnitt);
        Assert.Contains("Gelungen 9 % 10 % 10 % geschrieben und", abschnitt);
        Assert.Contains("26.12.2026, 14:06", abschnitt);
        Assert.Contains("nicht übernommen", abschnitt);
        Assert.Contains("8 %", abschnitt);
        Assert.Contains("abgelehnt, nichts", abschnitt);
        Assert.Contains("Fehler 4", abschnitt);
        Assert.Equal(2, Anzahl(abschnitt, "Ergebnis unbekannt"));
        Assert.True(abschnitt.IndexOf("Gelungen", StringComparison.Ordinal)
            < abschnitt.IndexOf("Unterbrochen", StringComparison.Ordinal));
        // Was niemand kennt, ist ein offener Punkt.
        Assert.Contains("Ergebnis einer Änderung am Gerät unbekannt: Unterbrochen", text);
        Assert.Contains("Ergebnis einer Änderung am Gerät unbekannt: Verloren", text);
    }

    // Eine spätere bestätigte Änderung derselben Einstellung klärt, was gilt.
    [Theory]
    [InlineData(Schreibstand.Bestaetigt, 7, false)]
    [InlineData(Schreibstand.Bestaetigt, 1, true)]
    [InlineData(Schreibstand.Abgelehnt, 7, true)]
    public void Unbekanntes_Ergebnis_bleibt_offen_bis_zur_Klaerung(Schreibstand andere, int minute, bool offen)
    {
        var d = Daten();
        d = d with
        {
            Aenderungen = [Aenderung(d, "Verloren", Schreibstand.Ungewiss, minute: 4), Aenderung(d, "Andere", andere, "10 %", minute)],
        };

        Assert.Equal(offen, Text(d).Contains("Ergebnis einer Änderung am Gerät unbekannt", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Schreibstand.Bestaetigt, true)]
    [InlineData(Schreibstand.Abgelehnt, false)]
    public void Zurueckgeschrieben_heisst_es_nur_wenn_es_gelang(Schreibstand stand, bool gelungen)
    {
        var d = Daten();
        var text = Text(d with
        {
            Aenderungen = [Aenderung(d, "Zurück", stand, "10 %") with { MachtRueckgaengig = Guid.NewGuid() }],
        });

        Assert.Equal(gelungen, text.Contains("alter Wert zurückgeschrieben", StringComparison.Ordinal));
        Assert.Equal(!gelungen, text.Contains("alten Wert zurückschreiben", StringComparison.Ordinal));
    }

    [Fact]
    public void Ohne_Aenderungen_kein_Abschnitt() => Assert.DoesNotContain("Änderungen am Gerät", Text(Daten()));

    [Fact]
    public void Offener_Wert_einer_Aenderung_ist_gekennzeichnet()
    {
        var d = Daten();
        Assert.Contains("offen, vom Installateur", Text(d with
        {
            Aenderungen = [Aenderung(d, "Strom", Schreibstand.Bestaetigt, "10 %", status: RegelStatus.Offen)],
        }));
        Assert.DoesNotContain("offen, vom Installateur", Text(d with
        {
            Aenderungen = [Aenderung(d, "Strom", Schreibstand.Bestaetigt, "10 %")],
        }));
    }

    [Fact]
    public void Offener_Wert()
    {
        var d = Daten("lv-15");
        d = d with { Ist = [Ist(d, "batterie.ladestrom", "200")] };

        Assert.Contains("offen, von Hand: 200 A", Text(d));
    }

    [Fact]
    public void Ausgelesener_Wert_ist_als_solcher_erkennbar()
    {
        var d = Daten("lv-15");
        d = d with { Ist = [Ist(d, "batterie.ladestrom", "200", Herkunft.Ausgelesen)] };

        var text = Text(d);

        Assert.Contains("offen, ausgelesen: 200 A", text);
        Assert.DoesNotContain("von Hand: 200 A", text);
    }

    [Fact]
    public void Nicht_bestaetigte_Werte_sind_sichtbar()
    {
        var text = Text(Daten());

        Assert.Contains("nicht bestätigt", text);
        Assert.DoesNotContain("✓", text);
        Assert.DoesNotContain("✔", text);
        // Ohne einen Istwert darf nirgends «bestätigt» ohne «nicht» oder «unbestätigt» stehen.
        Assert.Equal(Anzahl(text, "bestätigt"), Anzahl(text, "nicht bestätigt"));
    }

    [Theory]
    [InlineData("batterie.ladestrom", "240", false)]
    [InlineData("batterie.ladestrom", "240,0 A", false)]
    [InlineData("batterie.ladestrom", "100", true)]
    [InlineData("netzsignal", "on", false)]
    [InlineData("netzsignal", "aus", true)]
    [InlineData("netzcode", "EN50549 1 Switzerland", false)]
    [InlineData("netz.spannung", "230 / 400 V", false)]
    [InlineData("modbus.adresse", "2", false)]
    [InlineData("modbus.adresse", "0", true)]
    [InlineData("qu.q4", "−43,6", false)]
    [InlineData("qu.q4", "43.6", true)]
    public void Abweichungen_stehen_als_Wort_da(string id, string wert, bool abweichung)
    {
        var d = Daten();
        d = d with { Ist = [Ist(d, id, wert)] };

        var text = Text(d);

        Assert.Equal(abweichung, text.Contains("ABWEICHUNG"));
        Assert.Equal(abweichung, text.Contains("Abweichung bei"));
    }

    [Fact]
    public void Abgelehnte_Abweichung_steht_mit_Begruendung()
    {
        var d = Daten();
        d = d with
        {
            Ist = [Ist(d, "batterie.ladestrom", "100")],
            Entscheidungen =
                [new(d.Anlage.Id, "batterie.ladestrom", Entscheid.Abgelehnt, "Teure Leistungsspitzen")],
        };

        var text = Text(d);

        Assert.Contains("Abgelehnte Vorschläge", text);
        Assert.Contains("Begründung: Teure Leistungsspitzen", text);
    }

    [Fact]
    public void Pruefbericht_nennt_Vorschlaege_mit_Entscheid_und_nicht_Geprueftes()
    {
        var d = Daten(art: Berichtsart.Pruefung);
        var ist = new Dictionary<string, string>
        {
            ["batterie.ladestrom"] = "100",
            ["batterie.schwach"] = "30",
            ["netzsignal"] = "aus",
            ["netzcode"] = "unbekannt",
        };
        var ergebnis = Modul.Pruefe(d.Anlage.Eckdaten, ist);
        d = d with
        {
            Ist = [.. ist.Select(p => Ist(d, p.Key, p.Value))],
            Vorschlaege = ergebnis.Vorschlaege,
            NichtGeprueft = ergebnis.NichtGeprueft,
            Entscheidungen =
            [
                new(d.Anlage.Id, "batterie.ladestrom", Entscheid.Abgelehnt, "Kunde will es so"),
                new(d.Anlage.Id, "netzsignal", Entscheid.Angenommen, ""),
            ],
        };

        var text = Text(d);

        Assert.StartsWith("Prüfbericht", text);
        Assert.Contains("Entscheid: Abgelehnt", text);
        Assert.Contains("Entscheid: Angenommen", text);
        Assert.Contains("Entscheid: Offen", text);
        Assert.Contains("Begründung: Kunde will es so", text);
        Assert.Contains("Nicht geprüft:", text);
        Assert.Contains("Modbus SN (Modbus-Adresse)", text);
    }

    [Fact]
    public void Offene_und_verschobene_Schritte_stehen_vor_der_Tabelle()
    {
        var d = Daten();
        d = d with
        {
            Schritte = [.. d.Schritte.Select((s, i) => s with
            {
                Stand = i == 2 ? Schrittstand.Spaeter : i == 3 ? Schrittstand.Offen : s.Stand,
            })],
        };

        var text = Text(d);

        var tabelle = text.IndexOf("Einstellung Soll Ist Quelle Status", StringComparison.Ordinal);
        Assert.InRange(text.IndexOf("Auf später verschoben: Schritt 3", StringComparison.Ordinal), 0, tabelle);
        Assert.InRange(text.IndexOf("Noch offen: Schritt 4", StringComparison.Ordinal), 0, tabelle);
    }

    [Fact]
    public void Sperre_hat_Sollwert_und_Quelle()
    {
        var d = Daten();
        d = d with { Ist = [Ist(d, "sperre", "aus")] };

        Assert.Contains("Lock out all changes aus aus PDF S. 1 bestätigt", Text(d));
    }

    [Theory]
    // Die Zelle bricht um, darum hier nur das erste Wort.
    [InlineData("400", Herkunft.Abgetippt, "nochmals")]
    [InlineData("200", Herkunft.Abgetippt, "nochmals")]
    // Vom Gerät gelesen ist keine alte Bestätigung.
    [InlineData("200", Herkunft.Ausgelesen, "ABWEICHUNG")]
    public void Ueberholte_Bestaetigung_heisst_nochmals_pruefen(string wert, Herkunft herkunft, string status)
    {
        var d = Daten();
        d = d with
        {
            Ist = [Ist(d, "batterie.kapazitaet", wert, herkunft), Ist(d, "batterie.schwach", "10")],
            Schritte = [.. d.Schritte.Select(s => s with { Nachpruefen = s.Schritt.Id == "batterie" })],
        };

        var text = Text(d);

        var tabelle = text.IndexOf("Einstellung Soll Ist Quelle Status", StringComparison.Ordinal);
        Assert.InRange(text.IndexOf("Nochmals prüfen: Schritt 2: Batterie einstellen", StringComparison.Ordinal), 0, tabelle);
        Assert.Contains("Batt Mode – nochmals prüfen", text);
        Assert.Contains($"Batt Capacity 400 Ah {wert} Ah PDF S. 2 {status}", text);
        Assert.Equal(status == "ABWEICHUNG", text.Contains("Abweichung bei Batt Capacity"));
        Assert.Contains("Batt Set3 – erledigt", text);
    }

    [Fact]
    public void Pruefbericht_kennt_keine_Bestaetigung_der_Einrichtung()
    {
        var d = Daten(art: Berichtsart.Pruefung);
        d = d with { Schritte = [.. d.Schritte.Select(s => s with { Nachpruefen = true })] };

        Assert.DoesNotContain("ochmals prüfen", Text(d));
    }

    [Fact]
    public void Fehlendes_Foto_bei_sicherheitsrelevantem_Schritt()
    {
        var d = Daten();
        Assert.Contains("Foto fehlt", Text(d));

        var fotos = d.Schritte.Where(s => s.Schritt.Sicherheitsrelevant)
            .Select(s => Foto(d, s.Schritt.Id)).ToList();
        d = d with { Fotos = [.. fotos.Select(f => f.Item1)], FotoDateien = [.. fotos.Select(f => f.Item2)] };

        Assert.DoesNotContain("Foto fehlt", Text(d));
    }

    // Eine bestehende Anlage hat keine Einrichtung, dort lässt sich zu keinem Schritt ein Foto aufnehmen.
    [Fact]
    public void Pruefbericht_verlangt_keine_Schrittfotos() =>
        Assert.DoesNotContain("Foto fehlt", Text(Daten(art: Berichtsart.Pruefung)));

    [Theory]
    [InlineData("geloescht", "Die Datei fehlt")]
    [InlineData("kaputt", "beschädigt")]
    [InlineData("ohne-pfad", "Die Datei fehlt")]
    public void Unlesbares_Foto_wird_genannt_und_bricht_nicht_ab(string fall, string erwartet)
    {
        var d = Daten();
        var (foto, datei) = Foto(d, "netzcode");
        if (fall == "geloescht")
            File.Delete(datei.Pfad);
        if (fall == "kaputt")
            File.WriteAllBytes(datei.Pfad, [0xFF, 0xD8, 0xFF, 1, 2, 3]);
        d = d with { Fotos = [foto], FotoDateien = fall == "ohne-pfad" ? [] : [datei] };

        var text = Text(d);

        Assert.Contains(erwartet, text);
        Assert.Contains("Foto fehlt", text);
    }

    [Fact]
    public void Fotos_sind_eingebettet()
    {
        var d = Daten();
        var hoch = Foto(d, "netzcode", 300, 400);
        var quer = Foto(d, "signalinsel", 4000, 3000);
        d = d with { Fotos = [hoch.Item1, quer.Item1], FotoDateien = [hoch.Item2, quer.Item2] };

        using var pdf = PdfDocument.Open(Pdf(d));

        Assert.Equal(2, pdf.GetPages().Sum(s => s.GetImages().Count()));
    }

    [Fact]
    public void Umlaute_und_lange_Namen()
    {
        var name = "Zürcher Gebäudegenossenschaft Äußere Straße";
        name = (name + " Überbauung Mühlebächli Häuser Süd, Östlicher Flügel, Gebäude Nummer zwölf, Dachgeschoss Ökostrom")
            [..120].TrimEnd();
        name = name.PadRight(120, 'x');

        var text = Text(Daten(name: name));

        Assert.Equal(120, name.Length);
        Assert.Contains(name, text);
    }

    [Fact]
    public void Zeichen_ohne_Glyphe_brechen_nicht_ab()
    {
        var d = Daten(name: "Haus 🏠 中 −5\tOst");
        d = d with { Bemerkung = "Erste Zeile\r\nZweite Zeile \u0001" };

        var text = Text(d);

        Assert.Contains("Haus ? ? -5 Ost", text);
        Assert.Contains("Zweite Zeile", text);
    }

    [Fact]
    public void Nur_eingebettete_Schrift_und_keine_technischen_Kennungen()
    {
        var d = Daten();
        d = d with { NichtGeprueft = [.. d.Soll.Werte.Select(w => w.Id), "mikro-inverter", "fremd.wert"] };

        using var pdf = PdfDocument.Open(Pdf(d));
        var text = string.Join(' ', pdf.GetPages().SelectMany(s => s.GetWords()).Select(w => w.Text));

        Assert.All(pdf.GetPages().SelectMany(s => s.Letters), b => Assert.Contains("Noto Sans", b.FontName));
        Assert.All(d.NichtGeprueft.Where(id => id.Contains('.')), id => Assert.DoesNotContain(id, text));
        Assert.DoesNotContain("lv-12", text);
        Assert.Equal("Einstellprotokoll Haus Muster", pdf.Information.Title);
        Assert.True(string.IsNullOrEmpty(pdf.Information.Author));
    }

    [Fact]
    public void Unbekanntes_Modell_ohne_Sollwerte()
    {
        var d = Daten("unbekannt");
        d = d with { Ist = [Ist(d, "batterie.ladestrom", "100")] };

        var text = Text(d);

        Assert.Contains("Dieses Modell ist unbekannt", text);
        Assert.Contains("100", text);
        Assert.Contains("Ladestrom", text);
    }

    [Fact]
    public void Im_Pruefbericht_entscheidet_allein_die_Pruefung()
    {
        var d = Daten(art: Berichtsart.Pruefung);
        d = d with { Ist = [Ist(d, "batterie.ladestrom", "100")] };

        var text = Text(d);

        Assert.DoesNotContain("ABWEICHUNG", text);
        Assert.DoesNotContain("Abweichung bei", text);
    }

    [Fact]
    public void Bei_unbestaetigtem_Sollwert_gibt_es_keine_Abweichung()
    {
        var d = MitGrosserBatterie();
        d = d with { Ist = [Ist(d, "batterie.kapazitaet", "1200")] };

        var text = Text(d);

        Assert.DoesNotContain("ABWEICHUNG", text);
        Assert.DoesNotContain("Abweichung bei", text);
        Assert.Contains("Sollwert unbestätigt", text);
    }

    // Bei der Anlage eingetippt und nie am Gerät bestätigt: Das ist ein Plan, kein Istwert.
    [Fact]
    public void Nur_vorgesehener_Wert_steht_als_vorgesehen_da()
    {
        var d = Daten(module: 3);
        d = d with { Ist = [Ist(d, "batterie.ladestrom", "180")] };
        var ohne = Text(d);
        Assert.Contains("offen, von Hand:", ohne);

        var text = Text(d with { Vorgesehen = new HashSet<string> { "batterie.ladestrom" } });

        Assert.Contains("vorgesehen:", text);
        Assert.Contains("180 A", text);
        Assert.DoesNotContain("offen, von Hand:", text);
        Assert.DoesNotContain("von Hand 180", text);
        Assert.Contains("vorgesehen 180 A, am Gerät noch nicht bestätigt.", text);
        // Er zählt zu den Werten ohne Istwert.
        Assert.Equal(Unbestaetigt(ohne) + 1, Unbestaetigt(text));

        static int Unbestaetigt(string t) => int.Parse(System.Text.RegularExpressions.Regex.Match(t,
            "Ohne Istwert und damit nicht bestätigt: ([0-9]+) von").Groups[1].Value);
    }

    [Theory]
    [InlineData(Herkunft.Abgetippt, "offen, von Hand:")]
    [InlineData(Herkunft.Ausgelesen, "offen, ausgelesen:")]
    public void Istwert_zu_offenem_Sollwert_nennt_seine_Herkunft(Herkunft herkunft, string erwartet)
    {
        var d = MitGrosserBatterie();
        d = d with { Ist = [Ist(d, "batterie.kapazitaet", "1200", herkunft)] };

        var text = Text(d);

        // Die Zelle bricht um, dazwischen liest PdfPig die Nachbarspalten.
        Assert.Contains(erwartet, text);
        Assert.Contains("1200 Ah", text);
    }

    [Theory]
    [InlineData("lv-12", "lv-5")]
    [InlineData("hv-30", "hv-5")]
    public void Pruefbericht_nennt_den_Inbetriebnahmestrom_nie(string modell, string batterie)
    {
        var d = Anlage_(modell, batterie, Berichtsart.Pruefung);
        const string id = "netzladung.strom.inbetriebnahme";
        d = d with
        {
            Ist = [Ist(d, id, "5")],
            NichtGeprueft = [id],
            Entscheidungen = [new(d.Anlage.Id, id, Entscheid.Abgelehnt, "Alter Entscheid")],
        };

        var text = Text(d);

        Assert.DoesNotContain("Inbetriebnahme", text.Replace("bei der Inbetriebnahme", ""));
        Assert.DoesNotContain("Alter Entscheid", text);
    }

    [Theory]
    [InlineData(Berichtsart.Einrichtung)]
    [InlineData(Berichtsart.Pruefung)]
    public void Ohne_Solarleistung_ist_der_Sollwert_offen(Berichtsart art)
    {
        var d = Anlage_("lv-12", "lv-5", art, wp: 0);
        d = d with { Ist = [Ist(d, "solar.max", "9000")] };

        var text = Text(d);

        Assert.DoesNotContain(" 0 Wp", text);
        Assert.Contains("offen, von Hand:", text);
        Assert.Contains("Kein Sollwert für Max Solar Power", text);
        Assert.DoesNotContain("ABWEICHUNG", text);
    }

    [Theory]
    [InlineData(Berichtsart.Einrichtung)]
    [InlineData(Berichtsart.Pruefung)]
    public void Ueberholte_Ablehnung_wird_nicht_gedruckt(Berichtsart art)
    {
        var d = Daten(art: art);
        d = d with
        {
            Ist = [Ist(d, "batterie.ladestrom", "240")],
            Entscheidungen =
                [new(d.Anlage.Id, "batterie.ladestrom", Entscheid.Abgelehnt, "Teure Leistungsspitzen")],
        };

        var text = Text(d);

        Assert.DoesNotContain("Teure Leistungsspitzen", text);
        Assert.DoesNotContain("Abgelehnt", text);
    }

    [Fact]
    public void Kurze_Feldnamen_stehen_hinter_dem_deutschen_Namen()
    {
        var text = Text(Daten());

        Assert.Contains("am Gerät: A ", text);
        Assert.Contains("am Gerät: Batt ", text);
        Assert.Contains("Netzladestrom bei Inbetriebnahme (A)", Text(Daten("lv-15")));
    }

    [Fact]
    public void Felder_ohne_Sollwert_heissen_so()
    {
        var d = Daten();
        var text = Text(d with { Soll = Modul.Berechne(d.Anlage.Eckdaten) });

        Assert.Contains("Lock out all changes kein Sollwert – – ohne Sollwert", text);
    }

    [Fact]
    public void Ein_Schritt_wird_nicht_ueber_zwei_Seiten_verteilt()
    {
        for (var verschoben = 0; verschoben <= 10; verschoben++)
        {
            var d = Daten();
            d = d with
            {
                Schritte = [.. d.Schritte.Select((s, i) =>
                    i < verschoben ? s with { Stand = Schrittstand.Spaeter } : s)],
            };

            using var pdf = PdfDocument.Open(Pdf(d));
            foreach (var seite in pdf.GetPages())
            {
                var text = string.Join(' ', seite.GetWords().Select(w => w.Text));
                const string kopf = "Einstellung Soll Ist Quelle Status ";
                var stelle = text.IndexOf(kopf, StringComparison.Ordinal);
                if (stelle >= 0)
                    Assert.StartsWith("Schritt ", text[(stelle + kopf.Length)..]);
            }
        }
    }

    [Fact]
    public void Pruefbericht_ordnet_nach_Stufe_und_nennt_sie_oben()
    {
        var d = Daten(art: Berichtsart.Pruefung);
        d = d with
        {
            Vorschlaege =
            [
                new("batterie.ladestrom", Stufe.Optimierung, "100", "240", "G", "W", "M"),
                new("batterie.schwach", Stufe.Fehler, "30", "10", "G", "W", "M"),
                new("netzcode", Stufe.Sicherheit, "x", "EN50549_1_Switzerland", "G", "W", "M"),
            ],
        };

        var text = Text(d);

        int Stelle(string gesucht) => text.IndexOf(gesucht, StringComparison.Ordinal);
        var sicherheit = Stelle("Sicherheit: Abweichung bei Grid Mode");
        var fehler = Stelle("Fehler: Abweichung bei Low Batt");
        var optimierung = Stelle("Optimierung: Abweichung bei Max A Charge");
        Assert.True(sicherheit >= 0 && sicherheit < fehler && fehler < optimierung, text);
        Assert.True(Stelle("Stufe: Sicherheit") < Stelle("Stufe: Fehler"));
        Assert.True(Stelle("Stufe: Fehler") < Stelle("Stufe: Optimierung"));
    }

    [Theory]
    [InlineData(Berichtsart.Einrichtung)]
    [InlineData(Berichtsart.Pruefung)]
    public void Jede_Kennung_hat_einen_lesbaren_Namen(Berichtsart art)
    {
        var d = Daten(art: art);
        d = d with
        {
            NichtGeprueft = [.. Regelleser.LadeEingebettet().Regeln.Select(r => r.Id),
                "generator", "mikro-inverter", "sperre"],
        };

        Assert.DoesNotContain("Weiterer Wert", Text(d));
    }

    private static ProtokollDaten MitGrosserBatterie() => Anlage_("lv-12", "lv-16", Berichtsart.Einrichtung);

    private static ProtokollDaten Anlage_(string modell, string batterie, Berichtsart art, int wp = 9800)
    {
        var eck = new Eckdaten(modell, batterie, 4, wp, 0.92m, false, false);
        var d = Daten(art: art);
        return d with
        {
            Anlage = d.Anlage with { Eckdaten = eck },
            Soll = Satz(eck, art),
            Schritte = [.. Modul.Schritte(eck).Select(s => new SchrittMitStand(s, Schrittstand.Erledigt))],
            Modell = Modul.Modelle.First(m => m.Id == modell),
            Batterie = Modul.Batterien.First(b => b.Id == batterie),
        };
    }

    [Fact]
    public void Dateiname() =>
        Assert.Equal("Protokoll_Haus-A-B-Süd_2026-12-26.pdf",
            ProtokollErsteller.Dateiname(Daten(name: "Haus A/B: Süd")));

    [Theory]
    [InlineData("  ..Haus?*<>|\"\\ Nord.. ", "Protokoll_Haus-Nord_2026-12-26.pdf")]
    [InlineData("CON", "Protokoll_Anlage_2026-12-26.pdf")]
    [InlineData("lpt1.alt", "Protokoll_Anlage_2026-12-26.pdf")]
    [InlineData("///", "Protokoll_Anlage_2026-12-26.pdf")]
    public void Dateiname_ist_unter_Windows_gueltig(string name, string erwartet) =>
        Assert.Equal(erwartet, ProtokollErsteller.Dateiname(Daten(name: name)));

    [Fact]
    public void Dateiname_ist_begrenzt_und_beim_Pruefbericht_anders()
    {
        var datei = ProtokollErsteller.Dateiname(Daten(name: new string('ä', 300), art: Berichtsart.Pruefung));

        Assert.StartsWith("Pruefbericht_ää", datei);
        Assert.EndsWith("_2026-12-26.pdf", datei);
        Assert.Equal(120, datei.Length);
    }

    // Sonst könnte ein Protokoll aus der Demo wie eines von einer echten Anlage aussehen.
    [Fact]
    public void Demo_steht_auf_jeder_Seite_und_im_Dateinamen()
    {
        var echt = Daten(name: "Haus Muster");
        var demo = echt with { Demo = true, Bemerkung = string.Join('\n', Enumerable.Repeat("Zeile", 120)) };

        using var pdf = PdfDocument.Open(Pdf(demo));
        Assert.True(pdf.NumberOfPages > 1);
        Assert.All(pdf.GetPages(), s => Assert.Contains("DEMO", s.Text));
        Assert.Equal("DEMO_Protokoll_Haus-Muster_2026-12-26.pdf", ProtokollErsteller.Dateiname(demo));
        Assert.DoesNotContain("DEMO", Text(echt));
    }

    [Theory]
    [InlineData(Dateinamenform.Art, "Protokoll_Haus-Muster_2026-12-26.pdf")]
    [InlineData(Dateinamenform.Datum, "2026-12-26_Haus-Muster_Protokoll.pdf")]
    [InlineData(Dateinamenform.Kunde, "Familie-Beispiel_Haus-Muster_Protokoll_2026-12-26.pdf")]
    public void Form_des_Dateinamens(Dateinamenform form, string erwartet) =>
        Assert.Equal(erwartet, ProtokollErsteller.Dateiname(
            Daten(name: "Haus Muster") with { Namensform = form, Kunde = "Familie Beispiel" }));

    [Fact]
    public void Dateiname_mit_Kunde_haelt_dieselben_Grenzen()
    {
        var d = Daten(name: new string('a', 300), art: Berichtsart.Pruefung) with { Namensform = Dateinamenform.Kunde };

        Assert.StartsWith("aaa", ProtokollErsteller.Dateiname(d with { Kunde = null }));
        Assert.StartsWith("Kunde_", ProtokollErsteller.Dateiname(d with { Kunde = "con.x" }));
        var lang = ProtokollErsteller.Dateiname(d with { Kunde = new string('k', 300) });
        Assert.InRange(lang.Length, 100, 120);
        Assert.Matches("^k+_a+_Pruefbericht_2026-12-26.pdf$", lang);
        Assert.StartsWith("DEMO_", ProtokollErsteller.Dateiname(d with { Demo = true }));
    }

    [Theory]
    [InlineData(Berichtsart.Einrichtung)]
    [InlineData(Berichtsart.Pruefung)]
    public void Firma_steht_vor_dem_Titel(Berichtsart art)
    {
        using var bild = new SKBitmap(400, 100);
        bild.Erase(SKColors.SteelBlue);
        using var logo = bild.Encode(SKEncodedImageFormat.Png, 90);
        var d = Daten(art: art) with
        {
            Firma = new Firma("Muster Solar AG", "Beispielweg 1\n8000 Zürich", "000 000 00 00", logo.ToArray()),
        };

        var text = Text(d);

        Assert.StartsWith("Muster Solar AG Beispielweg 1 8000 Zürich 000 000 00 00", text);
        using var pdf = PdfDocument.Open(Pdf(d));
        Assert.Single(pdf.GetPage(1).GetImages());
    }

    [Fact]
    public void Firma_ist_freiwillig()
    {
        Assert.StartsWith("Einstellprotokoll", Text(Daten()));
        Assert.StartsWith("Einstellprotokoll", Text(Daten() with { Firma = new Firma("", " ", "", null) }));
        Assert.StartsWith("Nur Name Einstellprotokoll", Text(Daten() with { Firma = new Firma("Nur Name", "", "", null) }));
        // Ein beschädigtes Logo, etwa aus einem alten Backup, hält das Protokoll nicht auf.
        Assert.StartsWith("Muster AG", Text(Daten() with { Firma = new Firma("Muster AG", "", "", [1, 2, 3]) }));
    }

    [Fact]
    public void Keine_scharfen_S_in_eigenen_Texten()
    {
        // Alle festen Texte stehen im Quellcode des Projekts.
        var ordner = Path.Combine(Path.GetDirectoryName(Hier())!, "../../src/WrAssistent.Protokoll");
        // Ohne obj, dort liegen erzeugte Dateien.
        string[] dateien = [.. Directory.GetFiles(ordner, "*.cs"),
            .. Directory.GetFiles(Path.Combine(ordner, "Schrift"), "*.cs")];

        Assert.NotEmpty(dateien);
        Assert.All(dateien, d => Assert.DoesNotContain("ß", File.ReadAllText(d)));
    }

    private static string Hier([CallerFilePath] string pfad = "") => pfad;
}
