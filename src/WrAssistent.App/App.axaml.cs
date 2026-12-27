using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace WrAssistent.App;

public class App : Application
{
    public override void Initialize()
    {
        // So heisst die App in der Menüleiste des Mac.
        Name = Anwendung.Name;
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var fenster = new Hauptfenster(() =>
                Anwendungsstart.Starte(Anwendungsstart.Standardpfad, Registrierung.Standard()));
            desktop.MainWindow = fenster;
            if (OperatingSystem.IsMacOS())
            {
                NativeMenu.SetMenu(this, Macmenue(desktop));
            }

            Program.Instanz?.BeiWeiteremStart(() => Dispatcher.UIThread.Post(() => HoleNachVorn(fenster)));
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Neben dem Apfel. Ohne eigenes Menü stünde dort «About Avalonia» und der Rest auf Englisch.
    internal static NativeMenu Macmenue(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var beenden = new NativeMenuItem($"{Anwendung.Name} beenden") { Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta) };
        beenden.Click += (_, _) => desktop.TryShutdown();
        return [beenden];
    }

    private static void HoleNachVorn(Window fenster)
    {
        if (fenster.WindowState == WindowState.Minimized)
        {
            fenster.WindowState = WindowState.Normal;
        }

        fenster.Activate();
    }
}
