using System.Buffers.Binary;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeSchreiben;

// Modbus-Befehl 0x10, mehrere Register schreiben. Quelle: Deye-Protokoll V100, dort für Register 60 bis 499.
// Den einfacheren Befehl 0x06 bestätigen manche Geräte dieser Reihe, ohne ihn auszuführen.
internal static class Schreibrahmen
{
    public const byte Befehl = 0x10;
    public const int AntwortLaenge = 5;

    // Mehr als die sechs Nutzungszeiten schreibt die App nie auf einmal.
    private const int MaxWerte = 6;

    public static byte[] Pdu(ushort start, IReadOnlyList<ushort> werte)
    {
        ArgumentOutOfRangeException.ThrowIfZero(werte.Count, nameof(werte));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(werte.Count, MaxWerte, nameof(werte));
        var pdu = new byte[6 + (2 * werte.Count)];
        pdu[0] = Befehl;
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(1), start);
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(3), (ushort)werte.Count);
        pdu[5] = (byte)(2 * werte.Count);
        for (var i = 0; i < werte.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(6 + (2 * i)), werte[i]);
        }

        return pdu;
    }

    public static void PruefeAntwort(ReadOnlySpan<byte> pdu, ushort start, ushort anzahl)
    {
        if (pdu.Length == 2 && pdu[0] == (Befehl | 0x80))
        {
            throw new GeraeteFehler(pdu[1]);
        }

        if (pdu.Length != AntwortLaenge || pdu[0] != Befehl || BinaryPrimitives.ReadUInt16BigEndian(pdu[1..]) != start
            || BinaryPrimitives.ReadUInt16BigEndian(pdu[3..]) != anzahl)
        {
            throw new VerbindungsFehler("Die Antwort passt nicht zum Schreibbefehl.");
        }
    }
}
