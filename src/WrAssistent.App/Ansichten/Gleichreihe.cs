using Avalonia;
using Avalonia.Controls;

namespace WrAssistent.App.Ansichten;

/// <summary>
/// Eine Reihe gleich breiter Teile, die den Platz genau füllt. UniformGrid rundet jede Breite ab und
/// lässt rechts eine Lücke.
/// </summary>
public sealed class Gleichreihe : Panel
{
    public static readonly StyledProperty<double> AbstandProperty =
        AvaloniaProperty.Register<Gleichreihe, double>(nameof(Abstand));

    static Gleichreihe() => AffectsMeasure<Gleichreihe>(AbstandProperty);

    public double Abstand
    {
        get => GetValue(AbstandProperty);
        set => SetValue(AbstandProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var breite = Teilbreite(availableSize.Width);
        double hoehe = 0, breitestes = 0;
        foreach (var kind in Children)
        {
            kind.Measure(new Size(breite, availableSize.Height));
            hoehe = Math.Max(hoehe, kind.DesiredSize.Height);
            breitestes = Math.Max(breitestes, kind.DesiredSize.Width);
        }

        return new Size(Children.Count * breitestes + Luecken, hoehe);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var breite = Teilbreite(finalSize.Width);
        for (var i = 0; i < Children.Count; i++)
        {
            var links = Math.Round(i * (breite + Abstand));
            var rechts = Math.Round(i * (breite + Abstand) + breite);
            Children[i].Arrange(new Rect(links, 0, Math.Max(0, rechts - links), finalSize.Height));
        }

        return finalSize;
    }

    private double Luecken => Math.Max(0, Children.Count - 1) * Abstand;

    private double Teilbreite(double gesamt) =>
        Children.Count == 0 ? 0 : Math.Max(0, gesamt - Luecken) / Children.Count;
}
