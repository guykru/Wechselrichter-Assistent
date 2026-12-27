using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;

namespace WrAssistent.App.Tests;

// Lesbar draussen und im dunklen Technikraum: Kontrast nach WCAG 2.2, 4.5 für Text und 3 für Rahmen.
public sealed class FarbenTests
{
    public static TheoryData<string, string, double> Paare()
    {
        var paare = new TheoryData<string, string, double>();
        foreach (var grund in new[] { "Grund", "Flaeche", "BlauHell", "HinweisGrund", "WarnungGrund" })
        {
            paare.Add("Tinte", grund, 4.5);
        }

        foreach (var text in new[] { "TinteNeben", "BlauText", "BlauTextStark", "OffenText", "FehlerText" })
        {
            paare.Add(text, "Flaeche", 4.5);
            paare.Add(text, "Grund", 4.5);
        }

        paare.Add("BlauText", "BlauHell", 4.5);
        paare.Add("FehlerText", "WarnungGrund", 4.5);
        paare.Add("OffenText", "HinweisGrund", 4.5);
        paare.Add("AufDunkel", "Blau", 4.5);
        paare.Add("AufDunkel", "BlauDunkel", 4.5);
        paare.Add("AufDunkel", "Nacht", 4.5);
        paare.Add("NachtNeben", "Nacht", 4.5);
        paare.Add("Sonne", "Nacht", 4.5);
        paare.Add("AufSonne", "Sonne", 4.5);
        paare.Add("AufSonne", "SonneHell", 4.5);
        paare.Add("Rahmen", "Flaeche", 3);
        return paare;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Paare))]
    public void Kontrast_reicht_hell_und_dunkel(string vorne, string hinten, double mindestens)
    {
        foreach (var ansicht in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var (a, b) = (Leuchtdichte(vorne, ansicht), Leuchtdichte(hinten, ansicht));
            var kontrast = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
            Assert.True(kontrast >= mindestens, $"{vorne} auf {hinten}, {ansicht}: {kontrast:0.00}");
        }
    }

    private static double Leuchtdichte(string name, ThemeVariant ansicht)
    {
        Assert.True(Application.Current!.TryGetResource(name, ansicht, out var wert), $"{name} fehlt.");
        var farbe = Assert.IsAssignableFrom<ISolidColorBrush>(wert).Color;
        return (0.2126 * Kanal(farbe.R)) + (0.7152 * Kanal(farbe.G)) + (0.0722 * Kanal(farbe.B));

        static double Kanal(byte wert)
        {
            var c = wert / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }
}
