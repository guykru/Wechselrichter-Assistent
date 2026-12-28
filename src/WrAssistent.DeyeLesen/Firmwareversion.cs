using System.Globalization;

namespace WrAssistent.DeyeLesen;

/// <summary>Die Firmware, geschrieben wie unter Device Info am Display. Register: docs/plan-geraeteinfo.md, Status offen.</summary>
/// <param name="Main">Die Steuerung, drei Vierergruppen.</param>
/// <param name="Hmi">Das Display, zwei Vierergruppen.</param>
public sealed record Firmwareversion(string Main, string Hmi)
{
    public const int GruppenMain = 3;
    public const int GruppenHmi = 2;

    /// <summary>Null, wenn das Gerät nicht beide Versionen genannt hat. Eine halbe wäre beim Vergleich falsch.</summary>
    public static Firmwareversion? Lies(IReadOnlyDictionary<ushort, ushort> register) =>
        Gruppen(register, 14, 15, 11) is { } main && Gruppen(register, 17, 18) is { } hmi ? new Firmwareversion(main, hmi) : null;

    /// <summary>Bringt eine getippte Version in die Schreibweise des Displays.</summary>
    /// <returns>Null, wenn es keine Version mit so vielen Vierergruppen ist.</returns>
    public static string? Ordne(string text, int gruppen)
    {
        var zeichen = string.Concat(text.Where(z => !char.IsWhiteSpace(z) && z is not ('-' or '\u2010' or '\u2011' or '\u2013')))
            .ToUpperInvariant();
        return zeichen.Length == 4 * gruppen && zeichen.All(char.IsAsciiHexDigit)
            ? string.Join('-', zeichen.Chunk(4).Select(g => new string(g)))
            : null;
    }

    private static string? Gruppen(IReadOnlyDictionary<ushort, ushort> register, params ushort[] adressen)
    {
        // Nur Nullen oder nur 0xFFFF heisst: Das Gerät kennt die Angabe nicht.
        var worte = adressen.Select(a => register.TryGetValue(a, out var w) ? w : (ushort?)null).ToList();
        return worte.Contains(null) || worte.All(w => w == 0) || worte.All(w => w == 0xFFFF) ? null
            : string.Join('-', worte.Select(w => w!.Value.ToString("X4", CultureInfo.InvariantCulture)));
    }
}
