using System.Text;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

// ModellId ist null, wenn Typ oder Leistung zu keinem unterstützten Modell passen.
// ModellVonHand: Das Gerät hat sein Modell nicht vollständig gemeldet, der Installateur hat es gewählt.
public sealed record Geraet(Batterieart? Art, decimal? LeistungKw, string? ModellId, string Seriennummer,
    string Firmware, bool ModellVonHand = false);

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

        // Nennleistung in Zehntelwatt.
        decimal? leistung = register.Doppelwort(20, 21) is { } roh and > 0 ? roh / 10_000m : null;
        var modell = modelle.SingleOrDefault(m => m.Art == art && m.LeistungKw == leistung);

        // Von Hand ergänzt nur, was fehlt. Meldet das Gerät etwas anderes, bleibt es unbekannt.
        if (modell is null && modelle.SingleOrDefault(m => m.Id == modellVonHand) is { } gewaehlt
            && (art is null || art == gewaehlt.Art) && (leistung is null || leistung == gewaehlt.LeistungKw))
        {
            return new Geraet(gewaehlt.Art, gewaehlt.LeistungKw, gewaehlt.Id, Seriennummer(register),
                Firmware(register), ModellVonHand: true);
        }

        return new Geraet(art, leistung, modell?.Id, Seriennummer(register), Firmware(register));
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
