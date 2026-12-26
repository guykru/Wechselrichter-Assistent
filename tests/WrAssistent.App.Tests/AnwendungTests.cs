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

    // Beide Versionen dürfen denselben Stick benutzen. Keine zeigt oder löscht die Backups der anderen.
    [Fact]
    public void Backups_tragen_die_Version_im_Namen()
    {
        using var t = new Testumgebung();
        var ziel = Directory.CreateDirectory(Path.Combine(t.Ordner, "Stick")).FullName;
        var normal = Name == "Wechselrichter-Assistent";
        File.WriteAllText(Path.Combine(ziel, normal ? "wra-schreibtest-20260101-080000-anlagen-1.wrsicherung"
            : "wra-20260101-080000-anlagen-1.wrsicherung"), "");

        var pfad = t.Haupt.Dienste.Sicherung.Erstelle(ziel, "ein langes Passwort").Pfad!;

        Assert.Matches(normal ? @"^wra-\d{8}-" : @"^wra-schreibtest-\d{8}-", Path.GetFileName(pfad));
        Assert.Equal(pfad, Assert.Single(t.Haupt.Dienste.Sicherung.Vorhandene(ziel)).Pfad);
    }
}
