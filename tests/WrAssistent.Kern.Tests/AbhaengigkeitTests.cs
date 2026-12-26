using System.Reflection;

namespace WrAssistent.Kern.Tests;

public class AbhaengigkeitTests
{
    // Neue Projekte unter src/ hier eintragen. Fehlt eine Assembly, schlägt das Laden fehl.
    private static readonly string[] EigeneAssemblies =
    [
        "WrAssistent.Kern",
        "WrAssistent.Deye",
        "WrAssistent.Daten",
        "WrAssistent.Protokoll",
        "WrAssistent.App",
    ];

    private static readonly string[] NetzwerkAssemblies =
    [
        "System.Net.Http",
        "System.Net.Sockets",
    ];

    [Fact]
    public void Kern_kennt_keinen_Hersteller()
    {
        var fremde = Verweise("WrAssistent.Kern")
            .Where(name => name.StartsWith("WrAssistent", StringComparison.Ordinal));

        Assert.Empty(fremde);
    }

    [Fact]
    public void Kein_Netzwerkcode()
    {
        var verstoesse =
            from eigene in EigeneAssemblies
            from verweis in Verweise(eigene)
            where NetzwerkAssemblies.Contains(verweis)
            select $"{eigene} -> {verweis}";

        Assert.Empty(verstoesse);
    }

    private static IEnumerable<string> Verweise(string assembly) =>
        Assembly.Load(assembly).GetReferencedAssemblies().Select(verweis => verweis.Name!);
}
