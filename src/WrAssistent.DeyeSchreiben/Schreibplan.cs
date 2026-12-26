using System.Globalization;
using WrAssistent.DeyeLesen;
using WrAssistent.Kern;

namespace WrAssistent.DeyeSchreiben;

/// <summary>Was die App über die Anlage weiss. Passt das Gerät nicht dazu, wird nichts geschrieben.</summary>
/// <param name="Batterietyp">Bezeichnung auf dem Typenschild der Batterie.</param>
public sealed record Anlagenbezug(string ModellId, string Seriennummer, string BatterieId, string Batterietyp, int Module);

/// <summary>Ein gewünschter Wert im Format der Regeln, etwa «12», «ein» oder «alle ein».</summary>
public sealed record Zielwert(string SollwertId, string Wert, RegelStatus Status, Quelle Quelle);

public enum Postenstand { Schreibbar, SchonRichtig, Gesperrt }

/// <summary>Eine einzelne mögliche Änderung mit den Rohwerten vorher und nachher.</summary>
/// <param name="Grund">Warum gesperrt, sonst leer.</param>
/// <param name="Grenze">Bei Strömen die Obergrenze samt Rechnung.</param>
public sealed record Schreibposten(Zielwert Ziel, ushort Start, IReadOnlyList<ushort> Vorher,
    IReadOnlyList<ushort> Nachher, Postenstand Stand, string Grund, string Grenze = "")
{
    /// <summary>Gleiche Register, gleicher Ausgangswert, gleiches Ziel.</summary>
    public bool IstGleich(Schreibposten anderer) => Ziel.SollwertId == anderer.Ziel.SollwertId
        && Start == anderer.Start && Vorher.SequenceEqual(anderer.Vorher) && Nachher.SequenceEqual(anderer.Nachher);
}

/// <summary>Entscheidet, was geschrieben werden darf. Kennt kein Netz und ändert nichts.</summary>
public sealed class Schreibplan(Schreibkarte karte, IReadOnlyList<Modell> modelle, IReadOnlyList<Batterietyp> batterien,
    bool testversion)
{
    private const string Schwach = "batterie.schwach";
    private const string Ladestand = "nutzungszeiten.soc";
    private const string Kapazitaet = "batterie.kapazitaet";
    private const int Mindestabstand = 2;
    private const ushort NichtBelegt = 0xFFFF;

    /// <summary>Je Ziel ein Posten, in derselben Reihenfolge.</summary>
    public IReadOnlyList<Schreibposten> Erstelle(Auslesung auslesung, Anlagenbezug anlage,
        IReadOnlyList<Zielwert> ziele) => [.. ziele.Select(ziel => Baue(auslesung, anlage, ziel, e =>
        {
            int? zahl = e.Texte is null
                ? int.TryParse(ziel.Wert, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var z) ? z : null
                : e.Texte.TryGetValue(ziel.Wert, out var t) ? t : null;
            if (zahl is not { } wert)
            {
                return (null, $"Den Wert «{ziel.Wert}» kann die App hier nicht schreiben.");
            }

            return wert < e.Min || wert > (e.Max ?? ushort.MaxValue)
                ? (null, $"{ziel.Wert} liegt ausserhalb des erlaubten Bereichs.")
                : (Enumerable.Repeat((ushort)wert, e.Anzahl).ToArray(), "");
        }, ziele))];

    /// <summary>
    /// Stellt die eigenen Bits wieder auf einen früheren Stand. Der Bereich der Karte gilt nicht, denn der Wert
    /// stand schon im Gerät. Freigabe, Abstand und Stromgrenze gelten.
    /// </summary>
    public Schreibposten Rueckweg(Auslesung auslesung, Anlagenbezug anlage, string sollwertId,
        IReadOnlyList<ushort> alteRohwerte)
    {
        var eintrag = karte.Register.FirstOrDefault(e => e.Id == sollwertId);
        var ziel = new Zielwert(sollwertId, eintrag?.Text(alteRohwerte) ?? "", RegelStatus.Offen,
            new Quelle("Gerät", "Wert vor der Änderung"));
        return Baue(auslesung, anlage, ziel, e => alteRohwerte.Count == e.Anzahl
            ? ([.. alteRohwerte], "")
            : (null, "Der frühere Stand passt nicht zu dieser Einstellung."), [ziel]);
    }

    private Schreibposten Baue(Auslesung auslesung, Anlagenbezug anlage, Zielwert ziel,
        Func<Schreibeintrag, (ushort[]? Werte, string Grund)> deute, IReadOnlyList<Zielwert> alle)
    {
        if (karte.Register.FirstOrDefault(e => e.Id == ziel.SollwertId) is not { } e)
        {
            return new Schreibposten(ziel, 0, [], [], Postenstand.Gesperrt, "Diese Einstellung schreibt die App nicht.");
        }

        if (Lies(auslesung, e.Start, e.Anzahl) is not { } vorher)
        {
            return Gesperrt([], "Das Gerät hat diesen Wert nicht geliefert.");
        }

        if (Geraetegrund(auslesung, anlage, ziel.SollwertId) is { } geraetegrund)
        {
            return Gesperrt(vorher, geraetegrund);
        }

        if (vorher.Contains(NichtBelegt) || (e.RestMussNullSein && vorher.Any(v => (v & ~e.Maske) != 0)))
        {
            return Gesperrt(vorher, "Das Register ist bei diesem Gerät anders belegt als bekannt.");
        }

        if (!vorher.All(v => IstDeutbar(e, v, anlage.ModellId)))
        {
            return Gesperrt(vorher, "Was jetzt im Gerät steht, kann die App nicht deuten. Bitte am Display prüfen.");
        }

        var (werte, grund) = deute(e);
        if (werte is null)
        {
            return Gesperrt(vorher, grund);
        }

        // Neue Werte liegen schon im Bereich der Karte. Ein früherer Wert muss sich wenigstens deuten lassen. Bei Strömen
        // prüft die Stromgrenze unten beides.
        if (e.Strom is null && !werte.All(w => IstDeutbar(e, w, anlage.ModellId)))
        {
            return Gesperrt(vorher, "Den früheren Wert kann die App nicht deuten. Bitte am Display einstellen.");
        }

        var grenze = "";
        if (e.Strom is { } art)
        {
            var (hoechstens, text) = Stromgrenze(auslesung, anlage, art);
            grenze = text;
            if (hoechstens is not { } a || werte.Any(w => w > a))
            {
                return Gesperrt(vorher, text);
            }
        }

        ushort[] nachher = [.. vorher.Zip(werte, (alt, neu) => (ushort)((alt & ~e.Maske) | (neu & e.Maske)))];
        if (nachher.SequenceEqual(vorher))
        {
            return new Schreibposten(ziel, e.Start, vorher, nachher, Postenstand.SchonRichtig, "", grenze);
        }

        return Abstandsgrund(auslesung, ziel.SollwertId, nachher, alle) is { } abstand
            ? Gesperrt(vorher, abstand)
            : new Schreibposten(ziel, e.Start, vorher, nachher, Postenstand.Schreibbar, "", grenze);

        Schreibposten Gesperrt(ushort[] bisher, string warum) =>
            new(ziel, e.Start, bisher, [], Postenstand.Gesperrt, warum);
    }

    // Nach unten gibt es keine Grenze: Auch ein zu tiefer Wert lässt sich lesen und berichtigen.
    private bool IstDeutbar(Schreibeintrag e, ushort roh, string modellId) => e.Bits is not null || e.Maske == 1
        || (e.Texte is { } texte ? texte.Values.Contains(roh & e.Maske)
            : (roh & e.Maske) <= (e.Max ?? modelle.First(m => m.Id == modellId).GeraeteMaxA));

    /// <summary>
    /// Was unmittelbar vor dem Senden nochmals zu lesen ist: wer antwortet, wovon die Freigabe abhängt und zuletzt
    /// das Ziel selbst.
    /// </summary>
    internal IReadOnlyList<(ushort Start, ushort Anzahl)> Pruefbloecke(Schreibposten posten)
    {
        var ziel = karte.Register.First(e => e.Id == posten.Ziel.SollwertId);
        string[] noetig = ziel.Strom is not null ? [Kapazitaet]
            : ziel.Id == Schwach ? [Ladestand] : ziel.Id == Ladestand ? [Schwach] : [];
        return
        [
            (0, 16), (16, 7),
            .. karte.Register.Where(e => noetig.Contains(e.Id)).Append(ziel).Select(e => (e.Start, e.Anzahl)),
        ];
    }

    /// <summary>Der Stand mit neueren Registern. Erkennt auch das Gerät daraus neu.</summary>
    internal Auslesung Aktualisiere(Auslesung stand, IReadOnlyDictionary<ushort, ushort> neuer)
    {
        var register = new Dictionary<ushort, ushort>(stand.Register);
        foreach (var (nummer, wert) in neuer)
        {
            register[nummer] = wert;
        }

        return stand with { Geraet = Geraeteerkennung.Erkenne(register, modelle), Register = register };
    }

    private string? Geraetegrund(Auslesung auslesung, Anlagenbezug anlage, string sollwertId)
    {
        var geraet = auslesung.Geraet;
        if (geraet.ModellId is not { } modell)
        {
            return "Dieses Modell wird nicht unterstützt.";
        }

        if (geraet.ModellVonHand)
        {
            return "Das Gerät meldet sein Modell nicht selbst, es ist nur von Hand gewählt.";
        }

        if (modell != anlage.ModellId)
        {
            return "In den Eckdaten steht ein anderes Modell.";
        }

        if (geraet.Seriennummer.Length == 0
            || !geraet.Seriennummer.Equals(anlage.Seriennummer.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return "Die Seriennummer des Geräts stimmt nicht mit der Anlage überein.";
        }

        // «Im Test» zählt nur in der Testversion, und erst eine Freigabe ist an die Protokollversion gebunden.
        var freigabe = karte.Freigaben.FirstOrDefault(f => f.ModellId == modell);
        if (freigabe is null || (freigabe.Stand != Freigabestand.Frei && !testversion)
            || !freigabe.SollwertIds.Contains(sollwertId))
        {
            return "Diese Einstellung ist für dieses Modell nicht freigegeben.";
        }

        if (freigabe.Protokoll is { } protokoll && protokoll != Protokollversion(auslesung))
        {
            return $"Getestet ist die Protokollversion {protokoll}, dieses Gerät hat {Protokollversion(auslesung) ?? "eine unbekannte"}.";
        }

        return auslesung.Werte.FirstOrDefault(w => w.SollwertId == sollwertId) is { Status: RegelStatus.Bestaetigt }
            ? null
            : "Das Auslesen dieser Einstellung ist an diesem Modell noch nicht bestätigt.";
    }

    private static string? Protokollversion(Auslesung auslesung) =>
        auslesung.Register.TryGetValue(2, out var p) ? $"{p >> 8}.{p & 0xFF}" : null;

    // Empfohlener Strom je Modul mal Anzahl, höchstens was der Wechselrichter kann. Ohne Datenblatt keine Grenze
    // und damit kein Strom.
    private (int? Hoechstens, string Text) Stromgrenze(Auslesung auslesung, Anlagenbezug anlage, Stromart art)
    {
        var typ = Kurz(anlage.Batterietyp);
        if (karte.Batterien.FirstOrDefault(b => Kurz(b.Typenschild) == typ) is not { } batterie)
        {
            return (null, typ.Length == 0
                ? "Bei der Anlage fehlt der Batterietyp vom Typenschild. Ohne ihn schreibt die App keine Ströme."
                : $"Für die Batterie «{anlage.Batterietyp.Trim()}» fehlt ein belegter Strom. Bitte am Display einstellen.");
        }

        if (batterie.BatterieId != anlage.BatterieId || anlage.Module < 1
            || batterien.FirstOrDefault(b => b.Id == batterie.BatterieId) is not { } modul)
        {
            return (null, "Batterietyp und gewähltes Batteriemodul passen nicht zusammen, oder die Anzahl fehlt.");
        }

        var kapazitaet = karte.Register.First(e => e.Id == Kapazitaet);
        var soll = (long)anlage.Module * modul.KapazitaetAh;
        if (Lies(auslesung, kapazitaet.Start, 1) is not [var ah] || ah != soll)
        {
            return (null, $"Zu {anlage.Module} Modulen gehören {soll} Ah, im Gerät steht etwas anderes. "
                + "Zuerst Anzahl Module oder Batteriekapazität berichtigen.");
        }

        var jeModul = art == Stromart.Laden ? batterie.LadenJeModulA : batterie.EntladenJeModulA;
        var geraet = modelle.First(m => m.Id == anlage.ModellId).GeraeteMaxA;
        var summe = (long)jeModul * anlage.Module;
        return summe <= geraet
            ? ((int)summe, $"höchstens {summe} A: {anlage.Module} × {jeModul} A, {batterie.Typenschild} (Rechnung mit der Modulzahl offen)")
            : (geraet, $"höchstens {geraet} A: Grenze des Wechselrichters");
    }

    // «Batterie schwach» muss immer mindestens 2 % unter jeder Nutzungszeit liegen, auch zwischen zwei Änderungen.
    private string? Abstandsgrund(Auslesung auslesung, string sollwertId, ushort[] nachher, IReadOnlyList<Zielwert> alle)
    {
        if (sollwertId is not (Schwach or Ladestand))
        {
            return null;
        }

        var andere = karte.Register.First(e => e.Id == (sollwertId == Schwach ? Ladestand : Schwach));
        if (Lies(auslesung, andere.Start, andere.Anzahl) is not { } stand || stand.Any(w => w > 100))
        {
            return "Der Abstand zwischen «Batterie schwach» und den Nutzungszeiten lässt sich nicht prüfen.";
        }

        var (schwach, tiefste) = sollwertId == Schwach ? (nachher.Max(), stand.Min()) : (stand.Max(), nachher.Min());
        if (schwach + Mindestabstand <= tiefste)
        {
            return null;
        }

        return !alle.Any(z => z.SollwertId == andere.Id)
                ? "«Batterie schwach» muss mindestens 2 % unter den Nutzungszeiten liegen."
            : sollwertId == Schwach ? "Zuerst die Nutzungszeiten ändern, sonst fehlt der Abstand von 2 %."
            : "Zuerst «Batterie schwach» ändern, sonst fehlt der Abstand von 2 %.";
    }

    private static ushort[]? Lies(Auslesung auslesung, ushort start, int anzahl)
    {
        var werte = new ushort[anzahl];
        for (var i = 0; i < anzahl; i++)
        {
            if (!auslesung.Register.TryGetValue((ushort)(start + i), out werte[i]))
            {
                return null;
            }
        }

        return werte;
    }

    private static string Kurz(string text) => string.Concat(text.Where(z => !char.IsWhiteSpace(z))).ToUpperInvariant();
}
