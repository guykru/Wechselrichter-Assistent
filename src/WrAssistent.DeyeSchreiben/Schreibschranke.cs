using System.Collections.Frozen;

namespace WrAssistent.DeyeSchreiben;

/// <summary>
/// Die einzigen Register, die je ein Schreibbefehl erreicht. Bewusst fest im Code: Ein Fehler in der Schreibkarte
/// kann so weder Netzcode, Netzschutz noch Sonderfunktionen treffen.
/// </summary>
public static class Schreibschranke
{
    public static IReadOnlySet<ushort> Erlaubt { get; } = new ushort[]
    {
        102, 108, 109, 117, 128, 130, 145, 146,
        166, 167, 168, 169, 170, 171,
        172, 173, 174, 175, 176, 177,
        340,
    }.ToFrozenSet();
}
