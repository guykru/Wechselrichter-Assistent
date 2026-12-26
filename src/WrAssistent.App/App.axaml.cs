using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace WrAssistent.App;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var fenster = new Hauptfenster(() =>
                Anwendungsstart.Starte(Anwendungsstart.Standardpfad, Registrierung.Standard()));
            desktop.MainWindow = fenster;
            Program.Instanz?.BeiWeiteremStart(() => Dispatcher.UIThread.Post(() => HoleNachVorn(fenster)));
        }

        base.OnFrameworkInitializationCompleted();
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
