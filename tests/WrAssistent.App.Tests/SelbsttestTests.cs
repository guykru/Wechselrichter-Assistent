using Avalonia.Headless.XUnit;

namespace WrAssistent.App.Tests;

public sealed class SelbsttestTests : IDisposable
{
    private readonly string _ordner = Directory.CreateTempSubdirectory("wr-selbsttest-pruefung-").FullName;

    private string Protokoll => Path.Combine(_ordner, "selbsttest.log");

    public void Dispose() => Directory.Delete(_ordner, recursive: true);

    [AvaloniaFact]
    public void Selbsttest_besteht_und_raeumt_auf()
    {
        var code = Selbsttest.Laufe(Protokoll, () => { });

        var zeilen = File.ReadAllLines(Protokoll);
        Assert.True(code == 0, string.Join('\n', zeilen));
        Assert.Equal(7, zeilen.Count(z => z.StartsWith("OK ", StringComparison.Ordinal)));
        Assert.Equal("Selbsttest bestanden", zeilen[^1]);
        var arbeitsordner = zeilen.Single(z => z.StartsWith("Ordner: ", StringComparison.Ordinal))["Ordner: ".Length..];
        Assert.StartsWith(Path.GetTempPath(), arbeitsordner);
        Assert.False(Directory.Exists(arbeitsordner));
    }

    [AvaloniaFact]
    public void Selbsttest_nennt_den_gescheiterten_Teil()
    {
        var code = Selbsttest.Laufe(Protokoll, () => throw new DllNotFoundException("libBeispiel"));

        var text = File.ReadAllText(Protokoll);
        Assert.Equal(1, code);
        Assert.Contains("FEHLER Oberfläche und Schriften", text);
        Assert.Contains("libBeispiel", text);
        Assert.EndsWith("Selbsttest nicht bestanden" + Environment.NewLine, text);
    }

    [AvaloniaFact]
    public void Selbsttest_ohne_schreibbares_Protokoll_scheitert() =>
        Assert.Equal(1, Selbsttest.Laufe(Path.Combine(_ordner, "fehlt", "selbsttest.log"), () => { }));

    [AvaloniaFact]
    public void Selbsttest_geht_auch_ohne_Protokoll() => Assert.Equal(0, Selbsttest.Laufe(null, () => { }));
}
