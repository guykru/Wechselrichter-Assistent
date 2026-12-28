using System.Text;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

// ModellId ist null, wenn Typ oder Leistung zu keinem unterstützten Modell passen.
// AndereArt: Das Gerät meldet eine Geräteart, die diese App nicht kennt, etwa einen Mikrowechselrichter.
// ModellVonHand: Das Gerät hat sein Modell nicht vollständig gemeldet, der Installateur hat es gewählt.
public sealed record Geraet(Batterieart? Art, decimal? LeistungKw, string? ModellId, string Seriennummer,
    string Firmware, bool ModellVonHand = false, string? AndereArt = null)
{
    /// <summary>Für die Firmware-Übersicht. Null, wenn das Gerät sie nicht vollständig nennt.</summary>
    public Firmwareversion? Version { get; init; }
}

// Register 0 bis 22, Quelle: ha-solarman deye_p3, gegengeprüft mit deye-controller. Status offen.
public static class Geraeteerkennung
{
    public static Geraet Erkenne(IReadOnlyDictionary<ushort, ushort> register, IReadOnlyList<Modell> modelle,
        string? modellVonHand = null)
    {
        Batterieart? art = register.TryGetValue(0, out var typ)
            ? typ switch
            {
                0x0005 or 0x0500 => Batterieart.Niedervolt,
                0x0006 or 0x0007 or 0x0008 or 0x0600 or 0x0601 => Batterieart.Hochvolt,
                _ => null,
            }
            : null;

        // Diese Codes führt deye_p3 als andere Gerätearten. Sie widerlegen auch ein Modell von Hand.
        var andere = typ switch
        {
            0x0002 or 0x0200 => "String-Wechselrichter",
            0x0003 or 0x0300 => "einphasiger Hybrid-Wechselrichter",
            0x0004 or 0x0400 => "Mikrowechselrichter",
            0x0103 => "Inselwechselrichter",
            0x0104 => "Energiespeicher",
            _ => null,
        };

        // Nennleistung in Zehntelwatt.
        decimal? leistung = register.Doppelwort(20, 21) is { } roh and > 0 ? roh / 10_000m : null;
        var modell = modelle.SingleOrDefault(m => m.Art == art && m.LeistungKw == leistung);

        // Von Hand ergänzt nur, was fehlt. Meldet das Gerät etwas anderes, bleibt es unbekannt.
        if (modell is null && andere is null && modelle.SingleOrDefault(m => m.Id == modellVonHand) is { } gewaehlt
            && (art is null || art == gewaehlt.Art) && (leistung is null || leistung == gewaehlt.LeistungKw))
        {
            return new Geraet(gewaehlt.Art, gewaehlt.LeistungKw, gewaehlt.Id, Seriennummer(register),
                Firmware(register), ModellVonHand: true) { Version = Firmwareversion.Lies(register) };
        }

        return new Geraet(art, leistung, modell?.Id, Seriennummer(register), Firmware(register),
            AndereArt: andere) { Version = Firmwareversion.Lies(register) };
    }

    private static string Seriennummer(IReadOnlyDictionary<ushort, ushort> register)
    {
        if (!register.Lies(3, 5, out var worte))
        {
            return "";
        }

        var text = new StringBuilder();
        foreach (var zeichen in worte.SelectMany(w => new[] { (char)(w >> 8), (char)(w & 0xFF) }))
        {
            if (char.IsAsciiLetterOrDigit(zeichen))
            {
                text.Append(zeichen);
            }
        }

        return text.ToString();
    }

    private static string Firmware(IReadOnlyDictionary<ushort, ushort> register) =>
        register.TryGetValue(2, out var protokoll) && register.Lies(14, 5, out var w)
            ? $"Protokoll {protokoll >> 8}.{protokoll & 0xFF}, Haupt {w[0]:X4}-{w[1]:X4}, "
                + $"Kommunikation {w[3]:X4}-{w[4]:X4}"
            : "";
}
