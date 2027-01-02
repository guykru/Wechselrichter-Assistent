using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Cloud;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Update;

namespace WrAssistent.App.Tests;

// Zeichnet die wichtigsten Zustände. Mit der Umgebungsvariable WR_BILDER=<Ordner> landen sie dort als PNG.
public sealed class BilderTests
{
    public static TheoryData<string, int, int> Faelle()
    {
        var faelle = new TheoryData<string, int, int>();
        foreach (var name in new[]
                 {
                     "start", "leer", "anlage", "anlage-offen", "anlage-hinweis", "einrichtung-hinweis", "pruefung-vorgesehen", "anlage-warnung", "anlage-gemerkt", "neu", "neu-gewaehlt", "hochvolt", "unbekannt",
                     "loeschen", "startfehler", "startfehler-rueckfrage", "start-nochmals", "einrichtung-gelesen", "protokoll-offen", "fokus-knopf", "fokus-feld",
                     "einrichtung", "einrichtung-offen", "einrichtung-vorschlag", "pruefung-gemerkt", "einrichtung-abweichung", "einrichtung-sicherheit",
                     "einrichtung-erledigt", "einrichtung-erinnern", "einrichtung-gemerkt", "einrichtung-nachpruefen", "einrichtung-nachpruefen-offen",
                     "einrichtung-hochvolt", "einrichtung-passwort", "einrichtung-passwort-leer", "einrichtung-passwort-spaeter", "protokoll", "protokoll-fertig", "protokoll-nachpruefen",
                     "pruefung", "pruefung-leer", "pruefung-ordnung", "pruefung-nochmals",
                     "backup-leer", "backup-gesichert", "backup-fehler", "backup-passwort", "backup-rueckfrage",
                     "kunden", "kunden-zuordnen", "kunden-nichts", "kunde", "kunde-bearbeiten", "kunde-neu", "neue-anlage", "neue-anlage-leer",
                     "datenschutz", "datenschutz-aus", "datenschutz-unklar",
                     "update", "update-da", "update-laedt", "update-fehler",
                     "cloud", "cloud-anlagen", "cloud-fehler",
                     "firmware", "firmware-leer", "firmware-eintragen", "firmware-anfrage",
                     "einstellungen", "einstellungen-voll", "einstellungen-passwort", "einstellungen-demo", "demo", "demo-kunde", "demo-gesperrt", "demo-auslesen", "demo-live",
                 })
        {
            faelle.Add(name, 1360, 900);
            faelle.Add(name, 1024, 640);
        }

        return faelle;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Faelle))]
    public Task Zustand_laesst_sich_zeichnen(string name, int breite, int hoehe) => Zeichne(name, breite, hoehe, l => l, "");

    // Das kleine Fenster dazu mit sehr grosser Schrift: Dort ist am wenigsten Platz.
    [AvaloniaTheory]
    [MemberData(nameof(Faelle))]
    public Task Auch_dunkel_und_sehr_gross(string name, int breite, int hoehe) => Zeichne(name, breite, hoehe,
        l => l with { Dunkel = true, Schrift = breite > 1100 ? Schriftgroesse.Normal : Schriftgroesse.SehrGross }, "-dunkel");

    // Ein einzeiliger Text, der breiter ist als sein Platz, wird mitten im Wort abgeschnitten.
    private static void PruefeLesbar(Window fenster) => Assert.All(
        fenster.Sichtbar<TextBlock>().Where(t => t.TextWrapping == TextWrapping.NoWrap
            && t.TextTrimming == TextTrimming.None && t.FindAncestorOfType<TextBox>() is null),
        t => Assert.True(t.TextLayout.Width <= t.Bounds.Width + 1, $"Abgeschnitten: «{t.Text}», {t.TextLayout.Width:0} statt {t.Bounds.Width:0}"));

    private static async Task Zeichne(string name, int breite, int hoehe, Func<Laptopwerte, Laptopwerte> laptop, string zusatz)
    {
        using var t = new Testumgebung(uhr: new Testuhr(), schutz: new Testschutz(name switch
        {
            "datenschutz-aus" or "kunden" => Plattenschutz.NichtVerschluesselt,
            "datenschutz-unklar" => Plattenschutz.Unbekannt,
            _ => Plattenschutz.Geschuetzt,
        }));
        await t.Haupt.Schutz.Pruefe();
        await SicherungAnsichtTests.Bereite(t, name);
        t.Haupt.SpeichereLaptop(laptop);
        var fenster = Bereite(t, name, breite, hoehe);
        Halte(fenster, $"{name}-{breite}x{hoehe}{zusatz}");
        PruefeLesbar(fenster);

        if (fenster.Sichtbar<ScrollViewer>().FirstOrDefault(s => s.Name == "Rolle") is { } rolle
            && rolle.Extent.Height > rolle.Viewport.Height + 1)
        {
            // Dieselbe Seite noch einmal ganz, damit nichts ungesehen bleibt.
            fenster.Height = hoehe + Math.Ceiling((rolle.Extent.Height - rolle.Viewport.Height) * t.Haupt.Laptop.Faktor);
            Halte(fenster, $"{name}-{breite}x{hoehe}{zusatz}-ganz");
        }

        if (fenster != t.Fenster)
        {
            fenster.Close();
        }
    }

    private static Window Bereite(Testumgebung t, string name, int breite, int hoehe)
    {
        switch (name)
        {
            case "start":
                t.Lege(erledigt: 5);
                t.Lege(new("hv-30", "hv-5", 8, 28000, 0.92m, false, false), "Werkstatt Muster", ort: "Uster",
                    erledigt: 11);
                t.Lege(Testumgebung.Zwoelf with { Module = 2, Wp = 7200, CosPhi = 0.9m }, "Hof Vorlage",
                    ort: "Hinwil", erledigt: 11);
                t.Lege(name: "Haus Bestand", art: Anlagenart.Bestand, ort: "Stäfa");
                PruefungTests.Bereite(t, "pruefung-umstellen");
                t.StarteNeu();
                t.Haupt.Sicherung = new Sicherungsstand("Backup heute, 07:42", true);
                break;
            case "einstellungen-passwort":
                t.Haupt.Dienste.Geraetepasswort.Merke("Beispiel");
                t.Haupt.OeffneBereich(BereichId.Einstellungen);
                ((EinstellungenModell)t.Haupt.Inhalt!).Geraetepasswort!.OeffnenCommand.Execute(null);
                break;
            case "einstellungen-voll":
                FuelleEinstellungen(t);
                break;
            case "kunden" or "kunden-zuordnen" or "kunden-nichts":
                LegeKunden(t);
                t.Haupt.OeffneBereich(BereichId.Anlagen);
                var s = (StartModell)t.Haupt.Inhalt!;
                if (name == "kunden-zuordnen")
                {
                    s.Gruppen[^1].Anlagen[0].Zuordnung.UmschaltenCommand.Execute(null);
                }

                s.Suche = name == "kunden-nichts" ? "gibt es nicht" : "";
                break;
            case "kunde" or "kunde-bearbeiten":
                var beispiel = LegeKunden(t);
                t.Haupt.OeffneKunde(beispiel.Id);
                var k = (KundeModell)t.Haupt.Inhalt!;
                if (name == "kunde-bearbeiten")
                {
                    k.BearbeitenCommand.Execute(null);
                    k.Name = "";
                    k.BearbeitenCommand.Execute(null);
                    k.BesuchNotierenCommand.Execute(null);
                    k.BesuchSpeichernCommand.Execute(null);
                }

                for (var i = 0; i < 500 && k.Verlauf.SelectMany(z => z.Fotos).Any(f => f.Kachel.Bild is null); i++)
                {
                    Testumgebung.Ruhe();
                    Thread.Sleep(10);
                }

                break;
            case "kunde-neu":
                t.Haupt.NeuerKunde();
                break;
            case "neue-anlage" or "neue-anlage-leer":
                var fuer = LegeKunden(t);
                t.Haupt.NeueAnlageFuer(fuer);
                var n = (NeueAnlageModell)t.Haupt.Inhalt!;
                if (name == "neue-anlage")
                {
                    n.Vorlagen[1].Gewaehlt = true;
                }
                else
                {
                    n.Kunde = n.Kunden.Single(x => x.Id is null);
                    n.AnlegenCommand.Execute(null);
                }

                break;
            case "update" or "update-da" or "update-laedt" or "update-fehler":
                // Die Testversion hat den Bereich nicht.
                if (!t.HatUpdate)
                {
                    break;
                }

                t.Updates.Laden = (f, ende) =>
                {
                    f.Report(0.4);
                    return Task.Delay(Timeout.Infinite, ende);
                };
                if (name == "update-fehler")
                {
                    t.Updates.Antwort = () => Task.FromException<Updateangebot?>(new UpdateFehler(
                        "Keine Verbindung zu GitHub. Prüfe, ob der Laptop im Internet ist, und versuche es nochmals."));
                }

                t.Haupt.OeffneBereich(BereichId.Update);
                var update = (UpdateModell)t.Haupt.Inhalt!;
                if (name != "update")
                {
                    update.SucheCommand.Execute(null);
                }

                if (name == "update-laedt")
                {
                    update.InstalliereCommand.Execute(null);
                }

                break;
            case "cloud" or "cloud-anlagen" or "cloud-fehler":
                LegeKunden(t);
                t.Haupt.OeffneBereich(BereichId.Cloud);
                if (name != "cloud")
                {
                    BereiteCloud(t, fehler: name == "cloud-fehler");
                }

                break;
            case "firmware" or "firmware-leer" or "firmware-eintragen" or "firmware-anfrage":
                if (name != "firmware-leer")
                {
                    FirmwareTests.LegeBeispiele(t);
                }

                t.Haupt.OeffneFirmware();
                var firmware = (FirmwareModell)t.Haupt.Inhalt!;
                if (name == "firmware-eintragen")
                {
                    firmware.EintragenCommand.Execute(null);
                    firmware.Modell = firmware.Modelle[0];
                    firmware.Main = "2005";
                    firmware.SpeichernCommand.Execute(null);
                }
                else if (name == "firmware-anfrage")
                {
                    firmware.Zeilen[^1].Frage.Execute(null);
                }

                break;
            case "einstellungen":
                t.Haupt.OeffneBereich(BereichId.Einstellungen);
                break;
            case "einstellungen-demo" or "demo" or "demo-kunde" or "demo-gesperrt" or "demo-auslesen" or "demo-live":
                new Demomodus(t.Ordner).Baue(p => Demodaten.LegeAn(p, t.Haupt.Dienste.Modul, t.Haupt.Dienste.Uhr));
                t.StarteNeu();
                BereiteDemo(t, name);
                break;
            case "datenschutz" or "datenschutz-aus" or "datenschutz-unklar":
                if (name == "datenschutz-aus")
                {
                    var kopien = Directory.CreateDirectory(Path.Combine(t.Ordner, "vor-umstellung")).FullName;
                    File.WriteAllText(Path.Combine(kopien, "stand-4_2026-12-26_120000.db"), "alt");
                }

                t.Haupt.OeffneBereich(BereichId.Datenschutz);
                break;
            case "leer":
                break;
            case "anlage":
                t.Oeffne(t.Lege(erledigt: 5));
                break;
            case "anlage-offen":
                var m = t.Oeffne(t.Lege(new("lv-15", "lv-16", 3, 15000, 0.9m, true, true)));
                m.Sollwerte.First(z => z.Feld == "Max A Charge").Eingabe = "180";
                m.Sollwerte.First(z => z.Feld == "Max A Discharge").Eingabe = "400";
                t.Haupt.UebernimmEingaben();
                break;
            case "anlage-hinweis" or "pruefung-vorgesehen":
                var drei = t.Lege(Testumgebung.Zwoelf with { Module = 3 }, art: Anlagenart.Bestand);
                var mitHinweis = t.Oeffne(drei);
                mitHinweis.Sollwerte.First(z => z.Feld == "Max A Charge").Eingabe = "240";
                mitHinweis.Sollwerte.First(z => z.Feld == "Max A Discharge").Eingabe = "150";
                t.Haupt.UebernimmEingaben();
                if (name == "pruefung-vorgesehen")
                {
                    t.Haupt.OeffneAnlage(drei.Id, ReiterId.Pruefung);
                }

                break;
            case "einrichtung-hinweis":
                Einrichtung(t, Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1).Aktuell.Felder[2].Eingabe = "280";
                break;
            case "anlage-gemerkt" or "einrichtung-vorschlag" or "pruefung-gemerkt":
                foreach (var (id, wert) in new[] { ("batterie.ladestrom", "180"), ("batterie.entladestrom", "200") })
                {
                    t.Haupt.Dienste.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, id, wert, t.Haupt.Dienste.Jetzt));
                }

                var gleiche = t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1,
                    art: name == "pruefung-gemerkt" ? Anlagenart.Bestand : Anlagenart.Neu);
                if (name == "pruefung-gemerkt")
                {
                    t.Haupt.OeffneAnlage(gleiche.Id, ReiterId.Pruefung);
                    break;
                }

                foreach (var (id, farbe) in new[]
                         { ("typenschild-wechselrichter", SKColors.SteelBlue), ("typenschild-batterie", SKColors.DarkSeaGreen) })
                {
                    t.Haupt.Dienste.Fotos.Importiere(gleiche.Id, id, Testbild.Schreibe(t.Ordner, "foto.jpg", farbe));
                }

                var g = t.Oeffne(gleiche);
                g.ZeigeGemerkteCommand.Execute(null);
                for (var i = 0; i < 500 && (g.FotosWechselrichter.Kacheln[0].Bild ?? g.FotosBatterie.Kacheln[0].Bild) is null; i++)
                {
                    Testumgebung.Ruhe();
                    Thread.Sleep(10);
                }

                if (name == "einrichtung-vorschlag")
                {
                    t.Haupt.OeffneReiter(ReiterId.Einrichtung);
                }

                break;
            case "anlage-warnung":
                var w = t.Oeffne(t.Lege(erledigt: 5));
                w.WenigerModuleCommand.Execute(null);
                w.WenigerModuleCommand.Execute(null);
                w.WpText = "9.6";
                w.UebernimmEingaben();
                break;
            case "neu":
                t.LegeNeue();
                break;
            case "neu-gewaehlt":
                t.LegeNeue();
                t.Haupt.Gewaehlt!.Modelle[0].Gewaehlt = true;
                break;
            case "hochvolt":
                t.Oeffne(t.Lege(new("hv-29.9", "hv-5", 8, 28000, 0.95m, false, false), "Werkstatt Muster"));
                break;
            case "unbekannt":
                t.Oeffne(t.Lege(Testumgebung.Zwoelf with { ModellId = AnlageModell.AnderesModell }, "Neue Anlage", ort: ""));
                break;
            case "loeschen":
                t.Haupt.FrageLoeschen(t.Oeffne(t.Lege()));
                t.Haupt.Rueckfrage!.Nein.Execute(null);
                var fenster = t.Zeige(breite, hoehe);
                t.Haupt.FrageLoeschen(t.Haupt.Gewaehlt!);
                Testumgebung.Ruhe();
                return fenster;
            case "fokus-knopf" or "fokus-feld":
                t.Oeffne(t.Lege(erledigt: 5));
                var mitFokus = t.Zeige(breite, hoehe);
                if (name == "fokus-knopf")
                {
                    mitFokus.Finde<TextBox>("Ort").Focus();
                    mitFokus.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                }
                else
                {
                    mitFokus.Finde<ComboBox>("CosPhi").Focus(NavigationMethod.Tab);
                }

                return mitFokus;
            case "einrichtung":
                Einrichtung(t, erledigt: 5);
                break;
            case "einrichtung-erinnern" or "einrichtung-gemerkt":
                var hochvolt = t.Lege(new("hv-30", "hv-5", 8, 28000, 0.92m, false, false), "Werkstatt Muster", ort: "Uster",
                    erledigt: 11, kunde: t.LegeKunde("Muster Holzbau AG", "Industriestrasse 0, 8610 Uster"));
                t.StarteNeu();
                t.Haupt.OeffneAnlage(hochvolt.Id, ReiterId.Einrichtung);
                if (name == "einrichtung-gemerkt")
                {
                    ((EinrichtungModell)t.Haupt.Inhalt!).ErinnereCommand.Execute(null);
                    t.Haupt.OeffneAnlage(hochvolt.Id, ReiterId.Einrichtung);
                }

                break;
            case "einrichtung-offen":
                var offen = Einrichtung(t, Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
                offen.Aktuell.Felder[2].Eingabe = "180";
                offen.Bestaetige();
                break;
            case "einrichtung-passwort-leer":
                Einrichtung(t).Geraetepasswort!.SpeichernCommand.Execute(null);
                break;
            case "einrichtung-passwort" or "einrichtung-passwort-spaeter":
                t.Haupt.Dienste.Geraetepasswort.Merke("Beispiel");
                Einrichtung(t, erledigt: name == "einrichtung-passwort" ? 0 : 1);
                break;
            case "einrichtung-abweichung":
                var anders = Einrichtung(t, erledigt: 3).Aktuell;
                anders.Felder[0].WeicheAbCommand.Execute(null);
                anders.Felder[0].Eingabe = "15";
                break;
            case "einrichtung-sicherheit":
                var sicher = Einrichtung(t, erledigt: 7);
                ZeigeFotos(t, sicher, "netzcode");
                break;
            case "einrichtung-erledigt":
                var zurueck = Einrichtung(t, erledigt: 1);
                zurueck.Bestaetige();
                zurueck.Zurueck();
                break;
            case "einrichtung-nachpruefen":
                var vorher = Einrichtung(t, erledigt: 1);
                vorher.Bestaetige();
                var eck = t.Oeffne(t.Speicher.Alle().Single());
                eck.WenigerModuleCommand.Execute(null);
                eck.WenigerModuleCommand.Execute(null);
                t.Haupt.OeffneReiter(ReiterId.Einrichtung);
                ((EinrichtungModell)t.Haupt.Inhalt!).Oeffne("batterie");
                break;
            case "einrichtung-nachpruefen-offen":
                var alt = Einrichtung(t, Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
                alt.Aktuell.Felder[2].Eingabe = alt.Aktuell.Felder[3].Eingabe = "240";
                alt.Bestaetige();
                t.Oeffne(t.Speicher.Alle().Single()).WenigerModuleCommand.Execute(null);
                t.Haupt.OeffneReiter(ReiterId.Einrichtung);
                ((EinrichtungModell)t.Haupt.Inhalt!).Oeffne("batterie");
                break;
            case "protokoll-nachpruefen":
                Protokoll(t, fertig: true);
                foreach (var foto in t.Haupt.Dienste.Fotos.Fotos(t.Speicher.Alle().Single().Id).Take(1))
                {
                    File.Delete(t.Haupt.Dienste.Fotos.Pfad(foto));
                }

                t.Oeffne(t.Speicher.Alle().Single()).WenigerModuleCommand.Execute(null);
                t.Haupt.OeffneReiter(ReiterId.Protokoll);
                break;
            case "einrichtung-hochvolt":
                Einrichtung(t, new("hv-30", "hv-5", 8, 28000, 0.92m, true, false), erledigt: 12);
                break;
            case "protokoll" or "protokoll-fertig":
                Protokoll(t, fertig: name == "protokoll-fertig");
                break;
            case "pruefung" or "pruefung-leer" or "pruefung-ordnung" or "pruefung-nochmals":
                PruefungTests.Bereite(t, name);
                break;
            case "start-nochmals":
                Protokoll(t, fertig: true);
                var fertig = t.Oeffne(t.Speicher.Alle().Single());
                fertig.WenigerModuleCommand.Execute(null);
                fertig.WenigerModuleCommand.Execute(null);
                t.Haupt.OeffneBereich(BereichId.Anlagen);
                break;
            case "einrichtung-gelesen":
                var gelesen = t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
                foreach (var id in new[] { "batterie.ladestrom", "batterie.entladestrom" })
                {
                    t.Speicher.SpeichereIstwert(new Istwert(gelesen.Id, id, "40", t.Haupt.Dienste.Jetzt, Herkunft.Ausgelesen));
                }

                t.Haupt.OeffneAnlage(gelesen.Id, ReiterId.Einrichtung);
                break;
            case "protokoll-offen":
                var ohneSoll = Einrichtung(t, Testumgebung.Zwoelf with { ModellId = "lv-15" }, erledigt: 1);
                ohneSoll.Aktuell.Felder[2].Eingabe = ohneSoll.Aktuell.Felder[3].Eingabe = "180";
                ohneSoll.Bestaetige();
                t.Haupt.OeffneReiter(ReiterId.Protokoll);
                break;
            case "startfehler-rueckfrage":
                t.Lege();
                var sicherung = t.Haupt.Dienste.Sicherung.Erstelle(t.Ordner, SicherungAnsichtTests.Passwort);
                var defekt = StartfehlerModell.Aus(new DatenbankUnlesbar("Die Datei ist keine lesbare Datenbank."), "daten.db", new Testuhr());
                var rettung = new Hauptfenster(() => defekt) { Width = breite, Height = hoehe };
                defekt.Rettung!.Dialoge = new Testdialoge { Sicherung = sicherung.Pfad };
                defekt.Rettung.AndereDateiCommand.Execute(null);
                defekt.Rettung.Dateipasswort = SicherungAnsichtTests.Passwort;
                defekt.Rettung.DateipasswortPruefenCommand.Execute(null);
                rettung.Show();
                for (var i = 0; i < 1000 && defekt.Rettung.Bestaetigung is null; i++)
                {
                    Testumgebung.Ruhe();
                    Thread.Sleep(10);
                }

                return rettung;
            case "startfehler":
                var fehler = new Hauptfenster(() => StartfehlerModell.Aus(
                    new DatenbankUnlesbar("Die Datei «daten.db» ist keine lesbare Datenbank."), @"C:\Daten\daten.db"))
                { Width = breite, Height = hoehe };
                fehler.Show();
                return fehler;
        }

        return t.Zeige(breite, hoehe);
    }

    private static void BereiteCloud(Testumgebung t, bool fehler)
    {
        var stand = new DateTimeOffset(2026, 6, 15, 9, 55, 0, TimeSpan.Zero);
        t.Cloud[0].Bestand.AddRange(
        [
            new(1, "Haus Beispiel", "Familie Beispiel", "000 000 00 01", "Musterweg 1, 8706 Meilen", 7420, 83, Cloudzustand.Verbunden, stand),
            new(2, "Bauernhof Muster, Scheune und Werkstatt", "Hans Muster", "000 000 00 02", "Dorfstrasse 12, 8620 Wetzikon", 12850, 41, Cloudzustand.TeilweiseOffline, stand),
            new(3, "Ferienhaus", "", "", "", null, null, Cloudzustand.Offline, null),
        ]);
        if (fehler)
        {
            t.Cloud[0].Vorher = (_, _) => throw new CloudFehler("Deye Cloud nimmt die Anmeldung nicht an. Prüfe AppId, AppSecret, Benutzer und Passwort.", true);
        }

        var konto = ((CloudModell)t.Haupt.Inhalt!).Konten[0];
        (konto.AppId, konto.AppSecret, konto.Benutzer, konto.Passwort) = ("000000000000", "geheim", "info@example.com", "geheim");
        konto.AnmeldenCommand.Execute(null);
        if (!fehler)
        {
            var hof = konto.Zeilen.Single(z => z.Anlage.Id == 3);
            hof.Gewaehlt = true;
            konto.UebernehmenCommand.Execute(null);
            t.Haupt.Meldung = null;
            ((CloudModell)t.Haupt.Inhalt!).Konten[0].Zeilen.Single(z => z.Anlage.Id == 2).Gewaehlt = true;
        }
    }

    private static void BereiteDemo(Testumgebung t, string name)
    {
        switch (name)
        {
            case "einstellungen-demo":
                t.Haupt.OeffneBereich(BereichId.Einstellungen);
                break;
            case "demo-kunde":
                t.Haupt.OeffneKunde(t.Haupt.Kunden.Single(k => k.Name == "Familie Beispiel").Id);
                break;
            case "demo-gesperrt":
                t.Haupt.OeffneBereich(BereichId.Backup);
                break;
            case "demo-auslesen":
                t.Haupt.OeffneAnlage(t.Haupt.Anlagen.Single(a => a.Name == "Wohnhaus Vorlage").Anlage.Id, ReiterId.Auslesen);
                ((AuslesenModell)t.Haupt.Inhalt!).SucheCommand.Execute(null);
                Warte(() => ((AuslesenModell)t.Haupt.Inhalt!).HatZeilen);
                break;
            case "demo-live":
                t.Haupt.OeffneAnlage(t.Haupt.Anlagen.Single(a => a.Name == "Haus Beispiel").Anlage.Id, ReiterId.Live);
                Warte(() => ((LiveModell)t.Haupt.Inhalt!).HatWerte);
                break;
        }
    }

    // Alles erfunden.
    private static void FuelleEinstellungen(Testumgebung t)
    {
        var d = t.Haupt.Dienste;
        d.Firma.Speichere(new Firma("Muster Solar AG", "Beispielstrasse 0\n8000 Zürich", "000 000 00 00",
            Firmenlogo.Lies(Testbild.Schreibe(t.Ordner, "logo.png", SKColors.DarkOrange, 480, 160))));
        d.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "batterie.ladestrom", "180", d.Jetzt));
        d.Vorgaben.Speichere(new Vorgabe("lv-15", "lv-5", 4, "batterie.entladestrom", "200", d.Jetzt));
        d.Vorgaben.Speichere(new Vorgabe("lv-12", "lv-5", 4, "batterie.ladestrom", "200", d.Jetzt));
        t.Haupt.SpeichereLaptop(l => l with { PdfOrdner = Path.Combine(t.Ordner, "gibt-es-nicht") });
        t.Haupt.OeffneBereich(BereichId.Einstellungen);
        var zeile = ((EinstellungenModell)t.Haupt.Inhalt!).Standardwerte.First(z => z.KannAendern);
        zeile.AendernCommand.Execute(null);
        zeile.Eingabe = "900";
        zeile.SpeichernCommand.Execute(null);
    }

    private static void Warte(Func<bool> fertig)
    {
        for (var i = 0; i < 500 && !fertig(); i++)
        {
            Testumgebung.Ruhe();
            Thread.Sleep(10);
        }

        Assert.True(fertig());
    }

    // Alles erfunden. Zurück kommt der Kunde mit zwei Anlagen.
    private static Kunde LegeKunden(Testumgebung t)
    {
        var d = t.Haupt.Dienste;
        var kunde = t.LegeKunde();
        d.Kunden.Speichere(kunde with { Email = "beispiel@example.com", Notiz = "Schlüssel beim Nachbarn." });
        var haus = t.Lege(kunde: kunde, erledigt: 5);
        var ferien = t.Lege(name: "Ferienhaus Beispiel", ort: "Flums", erledigt: 11, kunde: kunde);
        t.Lege(new("hv-30", "hv-5", 8, 28000, 0.92m, false, false), "Werkstatt Muster", ort: "Uster", erledigt: 11,
            kunde: t.LegeKunde("Muster Holzbau AG", "Industriestrasse 0, 8610 Uster"));
        t.LegeKunde("Hof Vorlage", "");
        t.Lege(name: "Haus Bestand", art: Anlagenart.Bestand, ort: "Stäfa");
        foreach (var schritt in new[] { "typenschild-wechselrichter", "typenschild-batterie" })
        {
            d.Fotos.Importiere(haus.Id, schritt, Testbild.Schreibe(t.Ordner, "foto.jpg", SKColors.SteelBlue));
        }

        d.Verlauf.NotiereBesuch(kunde.Id, haus.Id, d.Jetzt.AddDays(-20), "Netzladung mit der Familie besprochen.");
        d.Verlauf.SpeichereProtokoll(new Verlaufseintrag(Guid.NewGuid(), null, ferien.Id, Verlaufsart.Einstellprotokoll,
            d.Jetzt.AddDays(-40), "Alle 11 Schritte eingestellt.", "protokoll.pdf"), [1]);
        var heute = DateOnly.FromDateTime(d.Jetzt.Date);
        d.Erinnerungen.Merke(kunde.Id, heute.AddDays(-3), "Nachfragen, ob der neue Zähler montiert ist.");
        d.Erinnerungen.Merke(kunde.Id, heute.AddYears(1), "Jahreskontrolle vereinbaren.");
        t.StarteNeu();
        return kunde;
    }

    private static EinrichtungModell Einrichtung(Testumgebung t, Eckdaten? eckdaten = null, int erledigt = 0)
    {
        t.Haupt.OeffneAnlage(t.Lege(eckdaten, erledigt: erledigt).Id, ReiterId.Einrichtung);
        return (EinrichtungModell)t.Haupt.Inhalt!;
    }

    private static void ZeigeFotos(Testumgebung t, EinrichtungModell m, string schritt)
    {
        foreach (var farbe in new[] { SKColors.SteelBlue, SKColors.DarkSeaGreen })
        {
            var pfad = Testbild.Schreibe(t.Ordner, "foto.jpg", farbe);
            t.Haupt.Dienste.Fotos.Importiere(t.Speicher.Alle().Single().Id, schritt, pfad);
        }

        t.Haupt.OeffneReiter(ReiterId.Einrichtung);
        m = (EinrichtungModell)t.Haupt.Inhalt!;
        for (var i = 0; i < 500 && m.Aktuell.Fotos.Kacheln.Any(k => k.Bild is null); i++)
        {
            Testumgebung.Ruhe();
            Thread.Sleep(10);
        }

        Assert.All(m.Aktuell.Fotos.Kacheln, k => Assert.NotNull(k.Bild));
    }

    private static void Protokoll(Testumgebung t, bool fertig)
    {
        var m = Einrichtung(t);
        var id = t.Speicher.Alle().Single().Id;
        while (t.Haupt.Inhalt == m)
        {
            if (fertig && m.Aktuell.Sicherheitsrelevant)
            {
                t.Haupt.Dienste.Fotos.Importiere(id, m.Aktuell.Id,
                    Testbild.Schreibe(t.Ordner, "foto.jpg", SKColors.SteelBlue));
            }

            if (m.Aktuell.Id == "batterie-schwach")
            {
                m.Aktuell.Felder[0].WeicheAbCommand.Execute(null);
                m.Aktuell.Felder[0].Eingabe = "15";
                m.Aktuell.Felder[0].Begruendung = "Wunsch des Kunden";
            }

            if (!fertig && m.Aktuell.Id == "cosphi")
            {
                m.Spaeter();
            }
            else
            {
                m.Bestaetige();
            }
        }

        var a = (AbschlussModell)t.Haupt.Inhalt!;
        if (fertig)
        {
            a.Bemerkung = "Zählerschrank beschriftet.\nKunde eingewiesen.";
            t.Haupt.Dialoge = new Testdialoge { Pdf = Path.Combine(t.Ordner, "Protokoll_Haus-Beispiel_2026-12-26.pdf") };
            var speichern = a.SpeicherePdfCommand.ExecuteAsync(null);
            for (var i = 0; i < 1000 && !speichern.IsCompleted; i++)
            {
                Testumgebung.Ruhe();
                Thread.Sleep(10);
            }

            Assert.True(a.PdfGespeichert);
        }
    }

    private static void Halte(Window fenster, string name)
    {
        Testumgebung.Ruhe();
        using var bild = fenster.CaptureRenderedFrame();
        Assert.NotNull(bild);
        Assert.Equal(new PixelSize((int)fenster.Width, (int)fenster.Height), bild.PixelSize);
        if (Environment.GetEnvironmentVariable("WR_BILDER") is { Length: > 0 } ordner)
        {
            Directory.CreateDirectory(ordner);
            bild.Save(Path.Combine(ordner, name + ".png"), PngBitmapEncoderOptions.Default);
        }
    }
}
