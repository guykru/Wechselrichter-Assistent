using WrAssistent.Attrappe;

namespace WrAssistent.Verbindung.Tests;

public class ModbusRahmenTests
{
    [Fact]
    public void Bekannte_Anfrage() =>
        Assert.Equal("01030000000AC5CD",
            Convert.ToHexString(ModbusRahmen.RtuAnfrage(1, 0, 10)));

    [Fact]
    public void Tcp_Anfrage() =>
        Assert.Equal("123400000006010300620010",
            Convert.ToHexString(ModbusRahmen.TcpAnfrage(0x1234, 1, 98, 16)));

    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    public void Falsche_Anzahl_Register(ushort anzahl)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ModbusRahmen.RtuAnfrage(1, 0, anzahl));
        Assert.Throws<ArgumentOutOfRangeException>(() => ModbusRahmen.TcpAnfrage(1, 1, 0, anzahl));
    }

    [Fact]
    public void Antwort_lesen() =>
        Assert.Equal([0x0102, 0xFFFE], ModbusRahmen.LiesRtuAntwort(Antwort(), 1, 2));

    // Deye hängt manchmal zwei Nullbytes an, weil die Prüfsumme doppelt gerechnet wird.
    [Fact]
    public void Doppelte_Nullen_am_Ende() =>
        Assert.Equal([0x0102, 0xFFFE], ModbusRahmen.LiesRtuAntwort([.. Antwort(), 0, 0], 1, 2));

    [Fact]
    public void Falsche_Pruefsumme()
    {
        var rahmen = Antwort();
        rahmen[4] ^= 1;
        Assert.Throws<VerbindungsFehler>(() => ModbusRahmen.LiesRtuAntwort(rahmen, 1, 2));
    }

    [Fact]
    public void Falsche_Adresse() =>
        Assert.Throws<VerbindungsFehler>(() => ModbusRahmen.LiesRtuAntwort(Antwort(), 2, 2));

    [Fact]
    public void Falsche_Anzahl_in_der_Antwort() =>
        Assert.Throws<VerbindungsFehler>(() => ModbusRahmen.LiesRtuAntwort(Antwort(), 1, 3));

    [Fact]
    public void Zu_kurz()
    {
        for (var laenge = 0; laenge < Antwort().Length; laenge++)
        {
            Assert.Throws<VerbindungsFehler>(
                () => ModbusRahmen.LiesRtuAntwort(Antwort().AsSpan(0, laenge), 1, 2));
        }
    }

    [Fact]
    public void Geraetefehler_nennt_Code()
    {
        var fehler = Assert.Throws<GeraeteFehler>(
            () => ModbusRahmen.LiesRtuAntwort(DeyeAttrappe.Rtu(1, [0x83, 2]), 1, 2));
        Assert.Equal(2, fehler.Code);
    }

    [Fact]
    public void Antwort_auf_anderen_Funktionscode() =>
        Assert.Throws<VerbindungsFehler>(
            () => ModbusRahmen.LiesRtuAntwort(DeyeAttrappe.Rtu(1, [4, 4, 1, 2, 3, 4]), 1, 2));

    private static byte[] Antwort() => DeyeAttrappe.Rtu(1, [3, 4, 0x01, 0x02, 0xFF, 0xFE]);
}
