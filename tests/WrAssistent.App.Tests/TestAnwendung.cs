using Avalonia;
using Avalonia.Headless;
using WrAssistent.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAnwendung))]

namespace WrAssistent.App.Tests;

// Die echte App mit ihren Stilen, gezeichnet mit Skia, aber ohne Bildschirm.
public static class TestAnwendung
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
