using System.Buffers.Binary;

namespace WrAssistent.Verbindung;

// Baut und liest Modbus-Rahmen. Es gibt nur Funktionscode 3, Holding-Register lesen.
public static class ModbusRahmen
{
    public const byte Lesen = 3;

    // Ein Deye-Gerät antwortete bei mehr als 16 Registern nicht mehr (deye-inverter-mqtt, Issue 141).
    public const ushort MaxRegister = 16;

    public static ushort Pruefsumme(ReadOnlySpan<byte> daten)
    {
        ushort crc = 0xFFFF;
        foreach (var b in daten)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1);
            }
        }

        return crc;
    }

    public static byte[] RtuAnfrage(byte adresse, ushort start, ushort anzahl) =>
        Rtu(adresse, LesePdu(start, anzahl));

    public static byte[] TcpAnfrage(ushort vorgang, byte adresse, ushort start, ushort anzahl) =>
        Tcp(vorgang, adresse, LesePdu(start, anzahl));

    internal static byte[] LesePdu(ushort start, ushort anzahl)
    {
        ArgumentOutOfRangeException.ThrowIfZero(anzahl);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(anzahl, MaxRegister);
        var pdu = new byte[5];
        pdu[0] = Lesen;
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(1), start);
        BinaryPrimitives.WriteUInt16BigEndian(pdu.AsSpan(3), anzahl);
        return pdu;
    }

    internal static byte[] Rtu(byte adresse, ReadOnlySpan<byte> pdu)
    {
        var rahmen = new byte[pdu.Length + 3];
        rahmen[0] = adresse;
        pdu.CopyTo(rahmen.AsSpan(1));
        BinaryPrimitives.WriteUInt16LittleEndian(rahmen.AsSpan(pdu.Length + 1), Pruefsumme(rahmen.AsSpan(0, pdu.Length + 1)));
        return rahmen;
    }

    internal static byte[] Tcp(ushort vorgang, byte adresse, ReadOnlySpan<byte> pdu)
    {
        var rahmen = new byte[pdu.Length + 7];
        BinaryPrimitives.WriteUInt16BigEndian(rahmen, vorgang);
        BinaryPrimitives.WriteUInt16BigEndian(rahmen.AsSpan(4), (ushort)(pdu.Length + 1));
        rahmen[6] = adresse;
        pdu.CopyTo(rahmen.AsSpan(7));
        return rahmen;
    }

    // Länge der Antwort ab dem Funktionscode.
    internal static int LeseAntwortLaenge(ushort anzahl) => 2 + (2 * anzahl);

    public static ushort[] LiesRtuAntwort(ReadOnlySpan<byte> rahmen, byte adresse, ushort anzahl) =>
        LiesPdu(LiesRtu(rahmen, adresse, LeseAntwortLaenge(anzahl)), anzahl);

    // Deye hängt manchmal zwei Bytes an, darum zählt die Länge aus der Antwort und nicht die des Rahmens.
    internal static byte[] LiesRtu(ReadOnlySpan<byte> rahmen, byte adresse, int pduLaenge)
    {
        var istFehler = rahmen.Length >= 2 && (rahmen[1] & 0x80) != 0;
        var laenge = istFehler ? 5 : pduLaenge + 3;
        if (rahmen.Length < laenge)
        {
            throw new VerbindungsFehler("Die Antwort ist zu kurz.");
        }

        var ohnePruefsumme = rahmen[..(laenge - 2)];
        if (BinaryPrimitives.ReadUInt16LittleEndian(rahmen[(laenge - 2)..]) != Pruefsumme(ohnePruefsumme))
        {
            throw new VerbindungsFehler("Die Prüfsumme der Antwort stimmt nicht.");
        }

        if (rahmen[0] != adresse)
        {
            throw new VerbindungsFehler($"Geantwortet hat Modbus-Adresse {rahmen[0]} statt {adresse}.");
        }

        return ohnePruefsumme[1..].ToArray();
    }

    public static ushort[] LiesPdu(ReadOnlySpan<byte> pdu, ushort anzahl)
    {
        if (pdu.Length == 2 && pdu[0] == (Lesen | 0x80))
        {
            throw new GeraeteFehler(pdu[1]);
        }

        if (pdu.Length != 2 + (2 * anzahl) || pdu[0] != Lesen || pdu[1] != 2 * anzahl)
        {
            throw new VerbindungsFehler("Die Antwort passt nicht zur Anfrage.");
        }

        var werte = new ushort[anzahl];
        for (var i = 0; i < anzahl; i++)
        {
            werte[i] = BinaryPrimitives.ReadUInt16BigEndian(pdu[(2 + (2 * i))..]);
        }

        return werte;
    }
}
