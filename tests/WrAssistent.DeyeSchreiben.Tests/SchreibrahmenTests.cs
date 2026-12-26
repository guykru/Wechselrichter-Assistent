using WrAssistent.Verbindung;

namespace WrAssistent.DeyeSchreiben.Tests;

public class SchreibrahmenTests
{
    [Fact]
    public void Befehl_Byte_fuer_Byte()
    {
        Assert.Equal([0x10, 0x01, 0x54, 0x00, 0x01, 0x02, 0x21, 0xFC], Schreibrahmen.Pdu(340, [8700]));
        Assert.Equal([0x10, 0x00, 0xA6, 0x00, 0x06, 0x0C, 0, 12, 0, 12, 0, 12, 0, 12, 0, 12, 0, 13],
            Schreibrahmen.Pdu(166, [12, 12, 12, 12, 12, 13]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void Kein_Wert_oder_sieben(int anzahl) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Schreibrahmen.Pdu(166, new ushort[anzahl]));

    [Fact]
    public void Antwort_passt() => Schreibrahmen.PruefeAntwort([0x10, 0x01, 0x54, 0x00, 0x01], 340, 1);

    [Theory]
    [InlineData(new byte[] { 0x10, 0x01, 0x55, 0x00, 0x01 })] // anderes Register
    [InlineData(new byte[] { 0x10, 0x01, 0x54, 0x00, 0x02 })] // andere Anzahl
    [InlineData(new byte[] { 0x06, 0x01, 0x54, 0x00, 0x01 })] // anderer Befehl
    [InlineData(new byte[] { 0x10, 0x01, 0x54, 0x00 })]
    public void Antwort_passt_nicht(byte[] pdu)
    {
        var fehler = Assert.Throws<VerbindungsFehler>(() => Schreibrahmen.PruefeAntwort(pdu, 340, 1));
        Assert.IsNotType<GeraeteFehler>(fehler);
    }

    [Fact]
    public void Geraetefehler_nennt_Code() =>
        Assert.Equal(2, Assert.Throws<GeraeteFehler>(() => Schreibrahmen.PruefeAntwort([0x90, 2], 340, 1)).Code);
}
