using System.Globalization;
using System.Text.RegularExpressions;
using WrAssistent.Kern;

namespace WrAssistent.Deye;

// Wie eine Eingabe mit dem Sollwert verglichen wird.
public enum Vergleich { Zahl, Adresse, Schalter, AlleEin, Text, Netzcode, Folge }

public sealed record Befund(string Grund, string Wirkung);

public sealed record Abweichung(Stufe Stufe, string Grund, string Wirkung,
    string? GrundHochvolt = null);

// Darunter und Darueber gelten für Zahlen, die vom Sollwert nach unten oder oben abweichen.
public sealed record Pruefregel(string Id, Vergleich Vergleich, Abweichung Sonst,
    Abweichung? Darunter, Abweichung? Darueber, Befund? Vorzeichen, Befund? Abstand);

// Vergleicht abgetippte oder gelesene Werte mit den Sollwerten. Jedes Ziel landet in genau
// einem von drei Ausgängen: Vorschlag, in Ordnung oder nicht geprüft. Im Zweifel nicht geprüft.
public static partial class Pruefer
{
    // Gilt nur, wenn die Anlage neu eingerichtet wird. An einer bestehenden Anlage zählt der
    // Strom für den Betrieb, darum ist dieser Wert weder Abweichung noch Lücke.
    internal const string NurInbetriebnahme = "netzladung.strom.inbetriebnahme";

    private const string Betriebsstrom = "netzladung.strom.betrieb";
    private const string Schwach = "batterie.schwach";
    private const string Untergrenze = "nutzungszeiten.soc";
    private const string SolarMax = "solar.max";

    // Nur hier ist «1.000» eindeutig, so schreibt das Gerät den Leistungsfaktor.
    private const string Leistungsfaktor = "pf";

    // Für dieses Feld am Gerät gibt es keinen Sollwert.
    private const string MikroInverter = "mikro-inverter";

    // Die Regeln decken den Betrieb mit Generator nicht ab.
    private const string Generator = "generator";

    private const decimal Mindestabstand = 2;

    private enum Urteil { Unlesbar, Gleich, Darunter, Darueber, Anders }

    public static Pruefergebnis Pruefe(Regelwerk werk, IReadOnlyList<Pruefregel> pruefungen,
        IReadOnlyList<Schrittvorlage> vorlagen, Eckdaten e,
        IReadOnlyDictionary<string, string> ist)
    {
        var soll = Rechner.Berechne(werk, e).Werte.ToDictionary(w => w.Id, StringComparer.Ordinal);
        var schritte = Schritte.Fuer(werk, vorlagen, e);
        var nachId = pruefungen.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var zuNah = ZuNah(ist);
        var hochvolt = werk.Modelle.Any(m => m.Id == e.ModellId && m.Art == Batterieart.Hochvolt);

        var vorschlaege = new List<Vorschlag>();
        var nichtGeprueft = new List<string>();
        foreach (var id in werk.Regeln.Select(r => r.Id).Where(id => id != NurInbetriebnahme))
        {
            if (!soll.TryGetValue(id, out var ziel)
                || ziel is not { Wert: { } wert, Status: RegelStatus.Bestaetigt }
                || (id == SolarMax && e.Wp == 0)
                || !ist.TryGetValue(id, out var eingabe)
                || string.IsNullOrWhiteSpace(eingabe))
            {
                nichtGeprueft.Add(id);
                continue;
            }

            var regel = nachId[id];
            var urteil = Beurteile(regel, ziel, eingabe.Trim());
            if (urteil == Urteil.Unlesbar)
            {
                nichtGeprueft.Add(id);
                continue;
            }

            // Fehlt der Abstand, weicht mindestens einer der beiden Werte vom Sollwert ab.
            // Er geht darum mit dem Vorschlag zu diesem Wert.
            if (urteil == Urteil.Gleich)
            {
                continue;
            }

            var abweichung = (urteil switch
            {
                Urteil.Darunter => regel.Darunter,
                Urteil.Darueber => regel.Darueber,
                _ => null,
            }) ?? regel.Sonst;
            var (stufe, grund, wirkung, grundHochvolt) = abweichung;
            if (hochvolt && grundHochvolt is not null)
            {
                grund = $"{grund} {grundHochvolt}";
            }

            if (regel.Vorzeichen is { } vorzeichen && IstVerdreht(wert, eingabe))
            {
                (grund, wirkung) = vorzeichen;
            }

            // Die Untergrenze über dem Sollwert rückt von der Grenze weg und ist nicht schuld.
            if (zuNah && regel.Abstand is { } abstand
                && !(id == Untergrenze && urteil == Urteil.Darueber))
            {
                stufe = Stufe.Fehler;
                grund = $"{grund} {abstand.Grund}";
                wirkung = $"{wirkung} {abstand.Wirkung}";
            }

            vorschlaege.Add(new Vorschlag(id, stufe, eingabe.Trim(), wert, grund, wirkung,
                Menuepfad(schritte, id)));
        }

        if (e.WeitererWechselrichter && schritte.Count > 0)
        {
            nichtGeprueft.Add(MikroInverter);
        }

        if (e.Generator && schritte.Count > 0)
        {
            nichtGeprueft.Add(Generator);
        }

        nichtGeprueft.AddRange(ist.Keys
            .Where(id => id != NurInbetriebnahme && !nachId.ContainsKey(id)
                && !nichtGeprueft.Contains(id))
            .Order(StringComparer.Ordinal));

        // OrderBy ist stabil: Innerhalb einer Stufe bleibt die Reihenfolge der Regeln.
        return new Pruefergebnis([.. vorschlaege.OrderBy(v => v.Stufe)], nichtGeprueft);
    }

    // Geprüft an den tatsächlichen Werten, auch wenn beide einzeln plausibel wirken.
    private static bool ZuNah(IReadOnlyDictionary<string, string> ist) =>
        Prozent(ist, Schwach) is { } schwach && Prozent(ist, Untergrenze) is { } unten
        && unten - schwach < Mindestabstand;

    private static decimal? Prozent(IReadOnlyDictionary<string, string> ist, string id) =>
        ist.TryGetValue(id, out var text) && text is not null
        && Lies(id, text, out var wert) && wert is >= 0 and <= 100
            ? wert
            : null;

    private static bool Lies(string id, string text, out decimal wert) =>
        Zahleneingabe.Lies(text, out wert)
        && (id == Leistungsfaktor || !EinTausend().IsMatch(text));

    private static Urteil Beurteile(Pruefregel regel, Sollwert ziel, string ist)
    {
        var soll = ziel.Wert!;
        return regel.Vergleich switch
        {
            Vergleich.Zahl => Zahlen(ziel, ist),
            Vergleich.Adresse => Adresse(ziel.Id, ist),
            Vergleich.Schalter => Gleich(Schalter(ist), Schalter(soll)),
            Vergleich.AlleEin => AlleEin(ist),
            Vergleich.Netzcode => Gleich(Netzcode(ist), Netzcode(soll)),
            Vergleich.Folge => Gleich(Folge(ist), Folge(soll)),
            _ => Gleich(Leerraum().Replace(ist, " "), soll),
        };
    }

    private static Urteil Gleich(string? ist, string? soll) =>
        ist is null ? Urteil.Unlesbar
        : string.Equals(ist, soll, StringComparison.OrdinalIgnoreCase) ? Urteil.Gleich
        : Urteil.Anders;

    // Negativ kann nur ein Wert mit Vorzeichen sein, also Q1 und Q4. Prozent gehen bis 100.
    private static Urteil Zahlen(Sollwert soll, string ist)
    {
        var ziel = Dezimal(soll.Wert!);
        var mitVorzeichen = soll.Id.StartsWith("qu.q", StringComparison.Ordinal);
        if (!Lies(soll.Id, ist, out var wert)
            || (wert < 0 && !mitVorzeichen)
            || (soll.Einheit == "%" && Math.Abs(wert) > 100))
        {
            return Urteil.Unlesbar;
        }

        return wert == ziel ? Urteil.Gleich : wert < ziel ? Urteil.Darunter : Urteil.Darueber;
    }

    // Jede Adresse ausser 0 ist recht. Modbus kennt 1 bis 247.
    private static Urteil Adresse(string id, string ist) =>
        !Lies(id, ist, out var wert) || wert != Math.Floor(wert) || wert is < 0 or > 247
            ? Urteil.Unlesbar
            : wert == 0 ? Urteil.Anders : Urteil.Gleich;

    private static string? Schalter(string text) => text.ToLowerInvariant() switch
    {
        "ein" or "an" or "on" => "ein",
        "aus" or "off" => "aus",
        _ => null,
    };

    private static Urteil AlleEin(string ist) =>
        Leerraum().Replace(ist, " ").ToLowerInvariant() switch
        {
            "alle ein" or "alle an" or "alle on" => Urteil.Gleich,
            "nicht alle ein" or "nicht alle an" or "nicht alle on"
                or "alle aus" or "alle off" or "aus" or "off" => Urteil.Anders,
            _ => Urteil.Unlesbar,
        };

    // Ohne Buchstaben oder Ziffern steht da kein Netzcode.
    private static string? Netzcode(string text) =>
        text.Any(char.IsLetterOrDigit) ? LeerraumOderStrich().Replace(text, "_") : null;

    // «230 / 400 Vac» und «230V/400V» meinen dasselbe wie «230/400».
    private static string? Folge(string text)
    {
        var ohne = Spannungseinheit().Replace(Leerraum().Replace(text, ""), "");
        return Zahlenfolge().IsMatch(ohne) ? ohne : null;
    }

    private static bool IstVerdreht(string soll, string ist) =>
        Zahleneingabe.Lies(ist, out var wert) && wert != 0 && wert == -Dezimal(soll);

    private static decimal Dezimal(string soll) =>
        decimal.Parse(soll, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture);

    private static string Menuepfad(IReadOnlyList<Schritt> schritte, string id)
    {
        // Niedervolt hat für den Betrieb keinen eigenen Schritt, es ist dasselbe Feld.
        var gesucht = id == Betriebsstrom
            && !schritte.Any(s => s.Felder.Any(f => f.SollwertId == id))
                ? NurInbetriebnahme
                : id;
        var (schritt, feld) = schritte
            .SelectMany(s => s.Felder, (s, f) => (s, f))
            .First(x => x.f.SollwertId == gesucht);
        return $"{schritt.Menue} > {schritt.Seite} > {feld.Name}";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Leerraum();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex LeerraumOderStrich();

    [GeneratedRegex("(?<=[0-9])(?:volt|vac|v)(?=/|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Spannungseinheit();

    [GeneratedRegex("^[0-9]+(?:/[0-9]+)+$")]
    private static partial Regex Zahlenfolge();

    [GeneratedRegex(@"^\s*[-\u2212\u2013]?1[.,]000(?![0-9])")]
    private static partial Regex EinTausend();
}

// Liest deye-pruefung.json so streng wie der Regelleser die Regeln.
public static class Pruefleser
{
    private const string Wurzel = "pruefung";

    public static IReadOnlyList<Pruefregel> LadeEingebettet(Regelwerk werk)
    {
        using var strom = typeof(Pruefleser).Assembly.GetManifestResourceStream("deye-pruefung.json")
            ?? throw new RegelFehler(Wurzel, "Die eingebetteten Prüftexte fehlen.");
        return Lade(strom, werk);
    }

    public static IReadOnlyList<Pruefregel> Lade(Stream json, Regelwerk werk)
    {
        using var dokument = Regelleser.Parse(json, Wurzel);
        var wurzel = new Regelleser.Objekt(dokument.RootElement, Wurzel);
        wurzel.NurErlaubt("version", "pruefungen");

        var version = wurzel.Text("version");
        if (version != werk.Version)
        {
            throw wurzel.Fehler($"Version {version} passt nicht zu den Regeln {werk.Version}.");
        }

        var fehlend = werk.Regeln.Select(r => r.Id)
            .Where(id => id != Pruefer.NurInbetriebnahme)
            .ToList();
        var pruefungen = new List<Pruefregel>();
        foreach (var element in wurzel.Elemente("pruefungen"))
        {
            var objekt = new Regelleser.Objekt(element, $"pruefungen[{pruefungen.Count}]");
            var id = objekt.Text("id");
            var o = objekt with { Id = id };
            if (!fehlend.Remove(id))
            {
                throw o.Fehler("Zu dieser Id gehört keine Regel, oder sie kommt doppelt vor.");
            }

            pruefungen.Add(LiesPruefregel(o, id));
        }

        return fehlend.Count == 0
            ? pruefungen
            : throw new RegelFehler(fehlend[0], "Zu dieser Regel fehlt die Prüfung.");
    }

    private static Pruefregel LiesPruefregel(Regelleser.Objekt o, string id)
    {
        o.NurErlaubt("id", "vergleich", "stufe", "grund", "wirkung", "darunter", "darueber",
            "vorzeichen", "abstand");

        var vergleich = o.Text("vergleich") switch
        {
            "zahl" => Vergleich.Zahl,
            "adresse" => Vergleich.Adresse,
            "schalter" => Vergleich.Schalter,
            "alle-ein" => Vergleich.AlleEin,
            "text" => Vergleich.Text,
            "netzcode" => Vergleich.Netzcode,
            "folge" => Vergleich.Folge,
            var anderer => throw o.Fehler($"Unbekannter Vergleich «{anderer}»."),
        };

        return new Pruefregel(id, vergleich, LiesAbweichung(o),
            LiesRichtung(o, "darunter"), LiesRichtung(o, "darueber"),
            LiesBefund(o, "vorzeichen"), LiesBefund(o, "abstand"));
    }

    private static Abweichung LiesAbweichung(Regelleser.Objekt o)
    {
        var stufe = o.Text("stufe") switch
        {
            "sicherheit" => Stufe.Sicherheit,
            "fehler" => Stufe.Fehler,
            "optimierung" => Stufe.Optimierung,
            var andere => throw o.Fehler($"Unbekannte Stufe «{andere}»."),
        };
        return new Abweichung(stufe, o.Text("grund"), o.Text("wirkung"));
    }

    private static Abweichung? LiesRichtung(Regelleser.Objekt o, string name)
    {
        if (!o.Hat(name))
        {
            return null;
        }

        var kind = o.Kind(name);
        kind.NurErlaubt("stufe", "grund", "wirkung", "grundHochvolt");
        var abweichung = LiesAbweichung(kind);
        return kind.Hat("grundHochvolt")
            ? abweichung with { GrundHochvolt = kind.Text("grundHochvolt") }
            : abweichung;
    }

    private static Befund? LiesBefund(Regelleser.Objekt o, string name)
    {
        if (!o.Hat(name))
        {
            return null;
        }

        var kind = o.Kind(name);
        kind.NurErlaubt("grund", "wirkung");
        return new Befund(kind.Text("grund"), kind.Text("wirkung"));
    }
}
