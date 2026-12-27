using Avalonia;

namespace WrAssistent.App;

internal static class Program
{
    internal static Einzelinstanz? Instanz { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        // Vor der Einzelinstanz: Der Selbsttest läuft auch neben einer offenen App.
        if (args is [Selbsttest.Schalter, ..])
        {
            return Selbsttest.Laufe(args.ElementAtOrDefault(1), () => BuildAvaloniaApp().SetupWithoutStarting());
        }

        using var instanz = Einzelinstanz.Beanspruche(Anwendung.Name);
        if (instanz is null)
        {
            // Das laufende Fenster kommt nach vorn, hier gibt es nichts mehr zu tun.
            return 0;
        }

        Instanz = instanz;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Der Avalonia-Designer sucht genau diese Methode.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect()
        .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true });
}
