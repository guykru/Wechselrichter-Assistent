using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace WrAssistent.App.Tests;

public sealed class AnwendungTests
{
#if SCHREIBTEST
    private const string Name = "Wechselrichter-Assistent Schreibtest";
#else
    private const string Name = "Wechselrichter-Assistent";
#endif

    // Die Testversion darf die Daten der normalen App nie öffnen, und man muss ihr ansehen, dass sie es ist.
    [AvaloniaFact]
    public void Name_gilt_fuer_Fenster_Kopf_und_Datenordner()
    {
        using var t = new Testumgebung();
        var fenster = t.Zeige();

        Assert.Equal(Name, fenster.Title);
        Assert.Contains(Name, fenster.Texte());
        Assert.Equal(Name, Path.GetFileName(Path.GetDirectoryName(Anwendungsstart.Standardpfad)));
        Assert.Equal(Name.EndsWith("Schreibtest", StringComparison.Ordinal),
            fenster.Sichtbar<Border>().Any(b => b.Name == "Testversion"));
    }
}
