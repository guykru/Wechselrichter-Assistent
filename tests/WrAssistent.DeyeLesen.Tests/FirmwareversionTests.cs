namespace WrAssistent.DeyeLesen.Tests;

public sealed class FirmwareversionTests
{
    [Fact]
    public void Liest_MAIN_und_HMI_wie_am_Display() =>
        Assert.Equal(new Firmwareversion("2005-1128-1807", "1001-C047"), Firmwareversion.Lies(Beispiel.MitInfo()));

    [Theory]
    [InlineData(11)]
    [InlineData(14)]
    [InlineData(18)]
    public void Fehlt_ein_Register_gibt_es_keine_halbe_Version(int adresse)
    {
        var register = Beispiel.MitInfo();
        register.Remove((ushort)adresse);
        Assert.Null(Firmwareversion.Lies(register));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0xFFFF)]
    public void Leere_Register_sind_keine_Version(int wert)
    {
        var register = Beispiel.MitInfo();
        (register[17], register[18]) = ((ushort)wert, (ushort)wert);
        Assert.Null(Firmwareversion.Lies(register));
    }

    [Theory]
    [InlineData("2005-1128-1807", 3, "2005-1128-1807")]
    [InlineData(" 1001 c047 ", 2, "1001-C047")]
    [InlineData("1001\u2013c047", 2, "1001-C047")]
    [InlineData("2005-1128", 3, null)]
    [InlineData("2005-1128-18G7", 3, null)]
    [InlineData("", 2, null)]
    public void Ordnet_getippte_Versionen(string text, int gruppen, string? erwartet) =>
        Assert.Equal(erwartet, Firmwareversion.Ordne(text, gruppen));
}
