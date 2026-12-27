using System.Reflection;

namespace WrAssistent.Kern.Tests;

public class AbhaengigkeitTests
{
    // Neue Projekte unter src/ hier eintragen, sonst schlägt Kein_Netzwerkcode fehl.
    private static readonly string[] EigeneAssemblies =
    [
        "WrAssistent.Kern",
        "WrAssistent.Deye",
        "WrAssistent.Daten",
        "WrAssistent.Protokoll",
        "WrAssistent.App",
        "WrAssistent.DeyeLesen",
        SchreibProjekt,
    ];

    // Einziges Projekt, das Schreibbefehle baut.
    private const string SchreibProjekt = "WrAssistent.DeyeSchreiben";

    // Die beiden Projekte, die ins Internet gehen, nur auf Knopfdruck: neue Versionen, und Anlagen aus der Cloud.
    private const string UpdateProjekt = "WrAssistent.Update";
    private const string CloudProjekt = "WrAssistent.Cloud";

    // Einziges Projekt mit Netzwerkcode fürs LAN. Dass es nur liest, prüft Verbindung_kann_nur_lesen.
    private const string NetzwerkProjekt = "WrAssistent.Verbindung";

    private static readonly string[] NetzwerkAssemblies =
    [
        "System.Net.Http",
        "System.Net.Sockets",
        "System.Net.Requests",
        "System.Net.WebClient",
        "System.Net.Mail",
        "System.Net.WebSockets.Client",
        "System.Net.Ping",
        "System.Net.NameResolution",
        "System.Net.Quic",
        "System.Net.Security",
        "System.Net.HttpListener",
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
        Assert.Empty(Projektordner().Except(EigeneAssemblies).Except([NetzwerkProjekt, UpdateProjekt, CloudProjekt]));

        var verstoesse =
            from eigene in EigeneAssemblies
            from verweis in Verweise(eigene)
            where NetzwerkAssemblies.Contains(verweis)
            select $"{eigene} -> {verweis}";

        Assert.Empty(verstoesse);
    }

    // Wer ins Internet geht, soll von Kunden, Anlagen und Geräten nichts wissen können.
    [Theory]
    [InlineData(UpdateProjekt)]
    [InlineData(CloudProjekt)]
    public void Wer_ins_Internet_geht_kennt_keine_Daten_der_App(string projekt)
    {
        Assert.DoesNotContain(Verweise(projekt), v => v.StartsWith("WrAssistent", StringComparison.Ordinal));
        Assert.DoesNotContain("System.Net.Http", Verweise(NetzwerkProjekt));
    }

#if !SCHREIBTEST
    // Das normale Setup enthält keinen Code, der auf ein Gerät schreiben kann. Kern.Tests sieht DeyeSchreiben nur
    // direkt, nicht über die App.
    [Fact]
    public void Normale_App_kann_nicht_schreiben() =>
        Assert.All(EigeneAssemblies.Except([SchreibProjekt]).Append(NetzwerkProjekt),
            eigene => Assert.DoesNotContain(SchreibProjekt, Verweise(eigene)));
#endif

    // Ordner unter src/ mit einer Projektdatei, gesucht ab dem Ordner der Projektmappe.
    private static List<string> Projektordner()
    {
        var wurzel = new DirectoryInfo(AppContext.BaseDirectory);
        while (wurzel is not null && !File.Exists(Path.Combine(wurzel.FullName, "WrAssistent.sln")))
        {
            wurzel = wurzel.Parent;
        }

        Assert.NotNull(wurzel);
        var ordner = Directory.GetDirectories(Path.Combine(wurzel.FullName, "src"))
            .Where(pfad => Directory.EnumerateFiles(pfad, "*.csproj").Any())
            .Select(pfad => Path.GetFileName(pfad))
            .ToList();
        Assert.NotEmpty(ordner);
        return ordner;
    }

    private static IEnumerable<string> Verweise(string assembly) =>
        Assembly.Load(assembly).GetReferencedAssemblies().Select(verweis => verweis.Name!);
}
