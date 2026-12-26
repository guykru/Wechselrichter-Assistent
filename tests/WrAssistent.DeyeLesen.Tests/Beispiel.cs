namespace WrAssistent.DeyeLesen.Tests;

// Registersatz eines erfundenen 15-kW-Geräts, das genau nach den Regeln eingestellt ist.
internal static class Beispiel
{
    public static Dictionary<ushort, ushort> Lv15()
    {
        var r = new Dictionary<ushort, ushort>();
        for (ushort a = 0; a < 700; a++)
        {
            r[a] = 0;
        }

        r[0] = 0x0500;
        r[1] = 1;
        r[2] = 0x0105;
        (r[3], r[4], r[5], r[6], r[7]) = (0x5445, 0x5354, 0x3030, 0x3030, 0x3031); // TEST000001
        r[14] = 0x2005;
        r[15] = 0x1128;
        (r[20], r[21]) = (150000 & 0xFFFF, 150000 >> 16);
        r[22] = 0x0203;
        r[98] = 1;
        r[102] = 400;
        r[108] = 200;
        r[109] = 210;
        r[117] = 10;
        r[128] = 190;
        r[130] = 1;
        r[141] = 1;
        r[142] = 2;
        r[145] = 1;
        r[146] = 0xFF;
        for (ushort i = 0; i < 6; i++)
        {
            r[(ushort)(166 + i)] = 12;
            r[(ushort)(172 + i)] = 1;
        }

        r[340] = 14500;
        return r;
    }
}
