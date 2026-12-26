using System.Globalization;

namespace WrAssistent.Kern.Tests;

public class ZahleneingabeTests
{
    [Theory]
    [InlineData("43,6", "43.6")]
    [InlineData("43.6", "43.6")]
    [InlineData(" 43.6 % ", "43.6")]
    [InlineData("\u221243.6", "-43.6")]
    [InlineData("\u201343,6 %", "-43.6")]
    [InlineData("-43.6", "-43.6")]
    [InlineData("240 A", "240")]
    [InlineData("400Ah", "400")]
    [InlineData("230 V", "230")]
    [InlineData("9800 W", "9800")]
    [InlineData("9800 wp", "9800")]
    [InlineData("12'000", "12000")]
    [InlineData("12\u2019000 Wp", "12000")]
    [InlineData("1'234'567.5", "1234567.5")]
    [InlineData("1.000", "1")]
    [InlineData("1,000", "1")]
    [InlineData("0.920", "0.920")]
    [InlineData("00", "0")]
    public void Lesbare_Zahlen(string text, string erwartet)
    {
        Assert.True(Zahleneingabe.Lies(text, out var wert));
        Assert.Equal(decimal.Parse(erwartet, CultureInfo.InvariantCulture), wert);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("%")]
    [InlineData("1.234,5")]
    [InlineData("1,234.5")]
    [InlineData("1.234.567")]
    [InlineData("9.800")]
    [InlineData("12,000")]
    [InlineData("12'00")]
    [InlineData("1'0000")]
    [InlineData("12 000")]
    [InlineData("43.")]
    [InlineData(".5")]
    [InlineData("4 3")]
    [InlineData("43.6 kW")]
    [InlineData("43.6 % %")]
    [InlineData("--5")]
    [InlineData("1e3")]
    [InlineData("ca. 40")]
    [InlineData("99999999999999999999999999999999")]
    public void Unlesbare_Zahlen(string text)
    {
        Assert.False(Zahleneingabe.Lies(text, out var wert));
        Assert.Equal(0m, wert);
    }
}
