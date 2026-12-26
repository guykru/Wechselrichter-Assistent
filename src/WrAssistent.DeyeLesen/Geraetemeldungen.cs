namespace WrAssistent.DeyeLesen;

/// <summary>Eine Warnung oder ein Fehler, wie ihn das Gerät meldet. Der Code steht so auch am Display.</summary>
public sealed record Geraetemeldung(string Code, string Text, string Hinweis, bool Fehler);

// Quellen: Fehlertabelle im Deye-Protokoll V100 (Kapitel 5.5) und in den Handbüchern SUN-3-12K und
// SUN-14-20K-SG05LP3-EU-SM2, Bits auch in ha-solarman deye_p3. Texte in eigenen Worten. Status offen.
public static class Geraetemeldungen
{
    private const string Unbekannt = "Bedeutung nicht bekannt";
    private const string ImHandbuch = "Code im Handbuch des Geräts nachschlagen.";
    private const string Neustart = "Gerät neu starten. Kommt der Fehler wieder, den Deye-Support fragen.";

    private static readonly Dictionary<int, (string Code, string Text, string Hinweis)> Warnungen = new()
    {
        [1] = ("W01", "Lüfter gestört", "Prüfen, ob die Lüfter frei drehen."),
        [2] = ("W02", "Phasen am Netzanschluss falsch", "Reihenfolge der Phasen am Netzanschluss prüfen."),
        [3] = ("Warnung, Bit 3", "Zähler antwortet nicht", "Anschluss und Einstellung des Zählers prüfen."),
        [30] = ("Warnung, Bit 30", "Batterie nicht gefunden", "Batterie, Sicherung und Datenkabel prüfen."),
        [31] = ("Warnung, Bit 31", "Verbindung zwischen parallelen Geräten schlecht",
            "Datenkabel zwischen den Wechselrichtern prüfen."),
    };

    private static readonly Dictionary<int, (string Text, string Hinweis)> Fehler = new()
    {
        [1] = ("Solareingang verpolt", "Polarität der Solarstränge prüfen."),
        [7] = ("Start des Batteriewandlers fehlgeschlagen", "Sicherung der Batterie prüfen, dann neu starten."),
        [10] = ("Interne Versorgung ausgefallen", "Einige Minuten warten. Hilft das nicht, den Logger abziehen."),
        [13] = ("Betriebsart geändert", "Eine Minute warten, die Meldung sollte von selbst verschwinden."),
        [15] = ("Überstrom auf der Wechselstromseite", "Last am Notstrom- und Hausanschluss prüfen, dann neu starten."),
        [16] = ("Fehlerstrom", "Solarkabel und Erdung prüfen, dann neu starten."),
        [18] = ("Überstrom auf der Wechselstromseite", "Last am Notstrom- und Hausanschluss prüfen, dann neu starten."),
        [20] = ("Überstrom auf der Gleichstromseite",
            "Anschluss von Solar und Batterie prüfen. Danach Gleich- und Wechselstrom ausschalten und nach einer Minute wieder ein."),
        [21] = ("Überstrom im Zwischenkreis", "Anschluss von Solar und Batterie prüfen, dann neu starten."),
        [22] = ("Not-Aus oder Fernabschaltung aktiv", "Prüfen, ob jemand das Gerät von aussen abgeschaltet hat."),
        [23] = ("Kurzzeitiger Fehlerstrom", "Solarkabel prüfen, dann neu starten."),
        [24] = ("Isolation der Solaranlage zu schlecht",
            "Anschlüsse der Solarstränge und Schutzleiter des Wechselrichters prüfen."),
        [26] = ("Zwischenkreis unsymmetrisch",
            "Kurz warten. Bleibt der Fehler, Gleich- und Wechselstrom ausschalten und nach einer Minute wieder ein."),
        [29] = ("Parallele Geräte finden sich nicht",
            "Datenkabel und Paralleleinstellungen der Wechselrichter prüfen."),
        [34] = ("Überstrom auf der Wechselstromseite", "Last am Notstromanschluss prüfen."),
        [35] = ("Kein Netz", "Netzanschluss und Schalter zwischen Wechselrichter und Netz prüfen."),
        [41] = ("Anlage mit parallelen Geräten gestoppt",
            "Ein anderer Wechselrichter meldet einen Fehler. Die Codes aller Geräte ansehen."),
        [42] = ("Netzspannung zu tief", "Netzspannung messen und Netzkabel prüfen."),
        [46] = ("Fehler an der Batterie", "Ladestand und Anschluss der Batterie prüfen."),
        [47] = ("Netzfrequenz zu hoch", "Netzfrequenz und Netzkabel prüfen."),
        [48] = ("Netzfrequenz zu tief", "Netzfrequenz und Netzkabel prüfen."),
        [49] = ("Fehler an der Batterie", "Ladestand und Anschluss der Batterie prüfen."),
        [55] = ("Spannung im Zwischenkreis zu hoch", "Spannung der Solarstränge und der Batterie prüfen."),
        [56] = ("Spannung im Zwischenkreis zu tief", "Batteriespannung prüfen und die Batterie laden."),
        [58] = ("BMS der Batterie antwortet nicht", "Datenkabel und Batterieeinstellungen prüfen."),
        [62] = ("Durch ein Signal von aussen gestoppt", "Prüfen, ob eine Fernsteuerung (DRM) angeschlossen ist."),
        [63] = ("Lichtbogen erkannt", "Anschlüsse der Solarstränge prüfen."),
        [64] = ("Kühlkörper zu heiss", "Umgebung und Belüftung prüfen. Gerät 10 Minuten ausschalten, dann neu starten."),
    };

    /// <summary>Fehler zuerst. Null, wenn nicht alle Wörter gelesen sind: Dann ist «keine Meldung» nicht belegt.</summary>
    internal static IReadOnlyList<Geraetemeldung>? Deute(IReadOnlyDictionary<ushort, ushort> register)
    {
        if (!register.Lies(553, 6, out var worte))
        {
            return null;
        }

        return
        [
            .. Bits(worte[2..]).Select(b => Fehler.TryGetValue(b + 1, out var f)
                ? new Geraetemeldung($"F{b + 1:00}", f.Text, f.Hinweis, true)
                : new Geraetemeldung($"F{b + 1:00}", Unbekannt, $"{ImHandbuch} {Neustart}", true)),
            .. Bits(worte[..2]).Select(b => Warnungen.TryGetValue(b, out var w)
                ? new Geraetemeldung(w.Code, w.Text, w.Hinweis, false)
                : new Geraetemeldung($"Warnung, Bit {b}", Unbekannt, "Am Display unter den Meldungen nachsehen.", false)),
        ];
    }

    // Erstes Wort zuerst, Bit 0 zuerst.
    private static IEnumerable<int> Bits(ushort[] worte) =>
        Enumerable.Range(0, worte.Length * 16).Where(b => (worte[b / 16] >> (b % 16) & 1) == 1);
}
