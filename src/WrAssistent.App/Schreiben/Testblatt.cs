using System.Globalization;
using System.Text;
using WrAssistent.Daten;
using WrAssistent.DeyeSchreiben;

namespace WrAssistent.App.Schreiben;

/// <summary>
/// Der Schreibtest als Text zum Weitergeben, ohne Seriennummer und IP-Adresse. Nur damit wechselt eine Einstellung in
/// der Schreibkarte auf «frei».
/// </summary>
internal static class Testblatt
{
    public static string Schreibe(Testlauf test, Geraetestand anfang, IReadOnlyList<Aenderung> alle, Geraetestand? ende,
        Schreibkarte karte, Func<string, string> feld, string version)
    {
        var text = new StringBuilder();
        Zeile($"Schreibtest vom {Zeit(test.Begonnen)}");
        Zeile($"App: {Anwendung.Name} {version}, Schreibkarte {karte.Version}");
        Zeile($"Modell: {anfang.ModellId}");
        Zeile($"Firmware: {anfang.Firmware}");
        Zeile($"Protokollversion: {(anfang.Register.TryGetValue(2, out var p) ? $"{p >> 8}.{p & 0xFF}" : "nicht gelesen")}");
        Zeile("Seriennummer: ausgeblendet");
        Zeile("");
        Zeile("ERGEBNIS");
        foreach (var id in Testlauf.Reihenfolge)
        {
            Zeile($"{id}: " + test.Stand(id, alle) switch
            {
                Einzelstand.Bestanden => "bestanden",
                Einzelstand.Geschrieben => "geschrieben, noch nicht zurückgeschrieben",
                _ => test.Eigene(alle).Any(a => a.SollwertId == id) ? "nicht bestanden" : "nicht geprüft",
            } + $" ({feld(id)})");
        }

        if (test.Stoppgrund(alle) is { } grund)
        {
            Zeile($"GESTOPPT: {grund}");
        }

        Zeile("");
        Zeile("ÄNDERUNGEN, die älteste zuerst");
        foreach (var a in test.Eigene(alle).Reverse())
        {
            Zeile($"{Zeit(a.Begonnen)} {a.SollwertId}{(a.MachtRueckgaengig is null ? "" : ", zurück")}: {a.Stand}. "
                + Rohwerte.Text(a.Start, ("vorher", a.Vorher), ("neu", a.Nachher), ("gelesen", a.Gelesen))
                + (test.SichtZu(a) is { } s ? s.Stimmt ? " Display stimmt." : " Display stimmt NICHT." : "")
                + (a.Hinweis.Length > 0 ? $" {a.Hinweis}" : ""));
        }

        Zeile("");
        Zeile("VERGLEICH MIT DEM ANFANG");
        if (ende is null)
        {
            Zeile("nicht gemacht oder durch eine spätere Änderung überholt");
        }
        else
        {
            var unterschiede = Testlauf.Unterschiede(anfang.Register, ende.Register, karte, feld);
            Zeile($"{Zeit(ende.Zeit)}: {(unterschiede.Count == 0 ? "alle gelesenen Register gleich" : "Unterschiede")}");
            unterschiede.ToList().ForEach(Zeile);
        }

        Zeile("");
        Zeile("ROHWERTE AM ANFANG");
        // 3 bis 7 ist die Seriennummer.
        foreach (var (register, wert) in anfang.Register.Where(r => r.Key is < 3 or > 7).OrderBy(r => r.Key))
        {
            Zeile($"{register} = {wert}");
        }

        return text.ToString();

        void Zeile(string inhalt) => text.Append(inhalt).Append('\n');
    }

    private static string Zeit(DateTimeOffset zeit) => zeit.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);
}
