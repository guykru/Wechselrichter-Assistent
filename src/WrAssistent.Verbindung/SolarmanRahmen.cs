using System.Buffers.Binary;

namespace WrAssistent.Verbindung;

// Solarman V5: verpackt einen Modbus-RTU-Rahmen für den Datenlogger.
// Quelle: pysolarmanv5.readthedocs.io, Seite «Solarman V5 Protocol».
internal static class SolarmanRahmen
{
    public const int KopfLaenge = 11;

    private const byte Start = 0xA5;
    private const byte Ende = 0x15;
    private const byte Wechselrichter = 0x02;
    private const ushort AnfrageCode = 0x4510;
    private const ushort AntwortCode = 0x1510;
    private const int AnfrageVorspann = 15;
    private const int AntwortVorspann = 14;

    public static byte[] Anfrage(byte laufnummer, uint loggerSerie, ReadOnlySpan<byte> rtu)
    {
        var rahmen = new byte[KopfLaenge + AnfrageVorspann + rtu.Length + 2];
        rahmen[0] = Start;
        BinaryPrimitives.WriteUInt16LittleEndian(rahmen.AsSpan(1), (ushort)(AnfrageVorspann + rtu.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(rahmen.AsSpan(3), AnfrageCode);
        rahmen[5] = laufnummer;
        BinaryPrimitives.WriteUInt32LittleEndian(rahmen.AsSpan(7), loggerSerie);
        rahmen[KopfLaenge] = Wechselrichter;
        rtu.CopyTo(rahmen.AsSpan(KopfLaenge + AnfrageVorspann));
        rahmen[^2] = Summe(rahmen);
        rahmen[^1] = Ende;
        return rahmen;
    }

    // Länge von allem, was nach dem Kopf noch kommt.
    public static int RestLaenge(ReadOnlySpan<byte> kopf)
    {
        if (kopf[0] != Start)
        {
            throw new VerbindungsFehler("Der Logger antwortet nicht im Solarman-Format.");
        }

        var laenge = BinaryPrimitives.ReadUInt16LittleEndian(kopf[1..]);
        return laenge <= 1024
            ? laenge + 2
            : throw new VerbindungsFehler("Die Antwort des Loggers ist unerwartet lang.");
    }

    // null heisst: Lebenszeichen oder Antwort auf eine frühere Anfrage, weiter warten.
    public static byte[]? LiesAntwort(ReadOnlySpan<byte> rahmen, byte laufnummer, uint loggerSerie)
    {
        if (rahmen[^1] != Ende || rahmen[^2] != Summe(rahmen))
        {
            throw new VerbindungsFehler("Die Prüfsumme des Loggers stimmt nicht.");
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(rahmen[3..]) != AntwortCode || rahmen[5] != laufnummer)
        {
            return null;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(rahmen[7..]) != loggerSerie)
        {
            throw new VerbindungsFehler("Die Seriennummer des Loggers stimmt nicht.");
        }

        var rtuStart = KopfLaenge + AntwortVorspann;
        if (rahmen.Length < rtuStart + 2 || rahmen[KopfLaenge] != Wechselrichter)
        {
            throw new VerbindungsFehler("Der Logger liefert keine Antwort des Wechselrichters.");
        }

        return rahmen[rtuStart..^2].ToArray();
    }

    // Summe aller Bytes ohne Start, Summe und Ende.
    private static byte Summe(ReadOnlySpan<byte> rahmen)
    {
        byte summe = 0;
        foreach (var b in rahmen[1..^2])
        {
            summe = unchecked((byte)(summe + b));
        }

        return summe;
    }
}
