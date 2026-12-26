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

    // Dazu, was «Geräteinfo» zeigt. Ein erfundener Vormittag in Betrieb.
    public static Dictionary<ushort, ushort> MitInfo()
    {
        var r = Lv15();
        r[11] = 0x1807;
        (r[17], r[18]) = (0x1001, 0xC047);
        (r[62], r[63], r[64]) = ((26 << 8) | 12, (27 << 8) | 7, (5 << 8) | 30);
        (r[210], r[211], r[212], r[213]) = (5760, 4800, 200, 240);
        (r[214], r[215], r[216], r[217]) = (64, 5312, 40, 1215);
        r[500] = 2;
        (r[514], r[515], r[516], r[518]) = (80, 75, 20000, 19000);
        (r[520], r[521], r[522]) = (21, 99, 10000);
        (r[524], r[525]) = (0, 1);
        (r[526], r[527], r[528]) = (182, 98765 & 0xFFFF, 98765 >> 16);
        (r[529], r[534], r[535]) = (314, 123456 & 0xFFFF, 123456 >> 16);
        (r[540], r[541]) = (1520, 1415);
        (r[551], r[552]) = (1, 0b0101);
        (r[586], r[587], r[588], r[590], r[591], r[592]) = (1215, 5312, 64, 65536 - 2125, 65536 - 4000, 400);
        (r[598], r[599], r[600], r[609]) = (2310, 2320, 2295, 5001);
        (r[672], r[673]) = (5000, 4500);
        (r[676], r[677], r[678], r[679]) = (6500, 77, 6400, 70);
        return r;
    }
}
