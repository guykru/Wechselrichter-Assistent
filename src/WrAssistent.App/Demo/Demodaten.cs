using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.Demo;

/// <summary>
/// Die Beispiele des Demo-Modus. Namen, Adressen und Nummern sind erfunden, die eingestellten Werte kommen aus den
/// Regeln. Alle Daten richten sich nach dem heutigen Tag, damit immer etwas fällig ist.
/// </summary>
internal static class Demodaten
{
    // Gilt nur beim Einrichten. Die Prüfung einer bestehenden Anlage fragt nicht danach.
    private const string Inbetriebnahme = "netzladung.strom.inbetriebnahme";

    public static void LegeAn(string pfad, IHerstellerModul modul, TimeProvider uhr)
    {
        using var dienste = new Dienste(Datenbank.Oeffne(pfad), modul, uhr, new Sitzungstresor()) { IstDemo = true };
        dienste.Firma.Speichere(new Firma("Muster Solar AG", "Beispielstrasse 0\n8000 Zürich", "000 000 00 00", null));
        LegeFertige(dienste);
        LegeLaufende(dienste);
        LegeBestehende(dienste);
        LegeFirmware(dienste);
    }

    // Dieselbe Version, die auch das simulierte Gerät meldet, und eine erfundene Antwort von Deye, die davon abweicht.
    private static void LegeFirmware(Dienste d)
    {
        var anlage = d.Anlagen.Alle().Single(a => a.Seriennummer == Demogeraet.Seriennummer);
        d.Firmware.Merke(new Firmwarestand(anlage.Id, anlage.Eckdaten.ModellId, anlage.Seriennummer, Demogeraet.Main,
            Demogeraet.Hmi, d.Jetzt.AddDays(-12)));
        d.Firmware.Speichere(new Firmwarefreigabe(anlage.Eckdaten.ModellId, "", "2005-1130-0000", Demogeraet.Hmi,
            "Erfundenes Beispiel", d.Jetzt.AddDays(-5)));
    }

    // Alles eingestellt, mit Protokoll, Besuchen und einem verbundenen Gerät für «Live».
    private static void LegeFertige(Dienste d)
    {
        var kunde = LegeKunde(d, "Familie Beispiel", "Musterweg 1, 8706 Meilen", "000 000 00 01",
            "Schlüssel beim Nachbarn.");
        var fertig = d.Jetzt.AddDays(-40);
        var anlage = LegeAnlage(d, kunde, "Haus Beispiel", "Meilen", Anlagenart.Neu,
            new Eckdaten("lv-12", "lv-5", 4, 9600, 0.92m, false, false), Demogeraet.Seriennummer, fertig);
        StelleEin(d, anlage, fertig, int.MaxValue);
        d.Anlagen.SetzeBemerkung(anlage.Id, "Zählerschrank beschriftet. Familie instruiert.");
        d.Anlagen.MerkeVerbindung(anlage.Id,
            new Verbindungsangaben(Demozugang.Fund.Ip, Demozugang.Fund.LoggerSerie));

        var daten = Protokollablage.Einrichtung(d, anlage.Id) with { Erstellt = fertig };
        using var pdf = new MemoryStream();
        new ProtokollErsteller().Schreibe(daten, pdf);
        Protokollablage.LegeInVerlauf(d, daten, pdf.ToArray());

        d.Verlauf.NotiereBesuch(kunde.Id, anlage.Id, fertig.AddHours(1), "Anlage in Betrieb genommen.");
        d.Verlauf.NotiereBesuch(kunde.Id, anlage.Id, d.Jetzt.AddDays(-12), "Netzladung mit der Familie besprochen.");
        d.Erinnerungen.Merke(kunde.Id, Heute(d).AddDays(-2), "Nachfragen, ob der neue Zähler montiert ist.");
        d.Erinnerungen.Merke(kunde.Id, Heute(d).AddYears(1), "Jahreskontrolle vereinbaren.");
    }

    // Mitten in der Einrichtung.
    private static void LegeLaufende(Dienste d)
    {
        var kunde = LegeKunde(d, "Muster Holzbau AG", "Industriestrasse 0, 8610 Uster", "000 000 00 02", "");
        var anlage = LegeAnlage(d, kunde, "Werkstatt Muster", "Uster", Anlagenart.Neu,
            new Eckdaten("hv-30", "hv-5", 8, 28000, 0.92m, false, false), "TEST000002", d.Jetzt.AddDays(-1));
        StelleEin(d, anlage, d.Jetzt.AddDays(-1), 5);
    }

    // Eine übernommene Anlage mit drei Fehlern für die Prüfung.
    private static void LegeBestehende(Dienste d)
    {
        var kunde = LegeKunde(d, "Hof Vorlage", "Beispielhof 3, 8340 Hinwil", "000 000 00 03", "");
        var anlage = LegeAnlage(d, kunde, "Wohnhaus Vorlage", "Hinwil", Anlagenart.Bestand,
            new Eckdaten("lv-12", "lv-5", 2, 7200, 0.9m, false, false), "TEST000003", d.Jetzt.AddDays(-3));
        foreach (var soll in d.Modul.Berechne(anlage.Eckdaten).Werte.Where(w => w.Id != Inbetriebnahme && w.Wert is not null))
        {
            d.Anlagen.SpeichereIstwert(new Istwert(anlage.Id, soll.Id,
                Demogeraet.Abweichungen.GetValueOrDefault(soll.Id, soll.Wert!), d.Jetzt.AddDays(-3), Herkunft.Abgetippt));
        }
    }

    // Derselbe Weg wie in der Einrichtung, wenn man jeden Schritt mit dem Sollwert bestätigt.
    private static void StelleEin(Dienste d, Anlage anlage, DateTimeOffset zeit, int anzahl)
    {
        var satz = d.Modul.Berechne(anlage.Eckdaten).FuerEinrichtung();
        var werte = satz.Werte.Where(w => w.Wert is not null).ToDictionary(w => w.Id, w => w.Wert!);
        var nachpruefung = new Nachpruefung(d.Einstellungen);
        foreach (var schritt in d.Modul.Schritte(anlage.Eckdaten).Take(anzahl))
        {
            d.Entscheide.BestaetigeSchritt(anlage.Id, schritt.Id, satz,
                [.. schritt.Felder.Where(f => werte.ContainsKey(f.SollwertId)).Select(f =>
                    new Istwert(anlage.Id, f.SollwertId, werte[f.SollwertId], zeit, Herkunft.Abgetippt))], []);
            nachpruefung.Bestaetigt(anlage.Id, schritt, satz, d.Anlagen.Schritte(anlage.Id));
        }
    }

    private static Kunde LegeKunde(Dienste d, string name, string adresse, string telefon, string notiz)
    {
        var kunde = new Kunde(Guid.NewGuid(), name, adresse, telefon, "beispiel@example.com", notiz);
        d.Kunden.Speichere(kunde);
        return kunde;
    }

    private static Anlage LegeAnlage(Dienste d, Kunde kunde, string name, string ort, Anlagenart art, Eckdaten eckdaten,
        string seriennummer, DateTimeOffset zeit)
    {
        var anlage = new Anlage(Guid.NewGuid(), name, ort, art, eckdaten, "", seriennummer, "", zeit);
        d.Kunden.LegeAn(anlage, null, kunde.Id);
        return anlage;
    }

    private static DateOnly Heute(Dienste d) => DateOnly.FromDateTime(d.Jetzt.Date);
}
