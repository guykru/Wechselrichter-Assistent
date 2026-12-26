using Avalonia;

namespace WrAssistent.App;

internal static class Program
{
    internal static Einzelinstanz? Instanz { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        using var instanz = Einzelinstanz.Beanspruche("Wechselrichter-Assistent");
        if (instanz is null)
        {
            // Das laufende Fenster kommt nach vorn, hier gibt es nichts mehr zu tun.
            return;
        }

        Instanz = instanz;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Der Avalonia-Designer sucht genau diese Methode.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
