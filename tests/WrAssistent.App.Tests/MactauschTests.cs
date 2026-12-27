using System.Diagnostics;
using WrAssistent.Update;

namespace WrAssistent.App.Tests;

public sealed class MactauschTests : IDisposable
{
    // Die Kennung einer Attrappe. Mit der echten hielte macOS sie für die installierte App.
    private const string Kennung = "io.github.guykru.wra-attrappe";

    private readonly string _ordner = Directory.CreateTempSubdirectory("wr-tausch-").FullName;

    private string App => Path.Combine(_ordner, "Programme", "Attrappe.app");

    private string Dmg => Path.Combine(_ordner, "neu.dmg");

    public void Dispose() => Directory.Delete(_ordner, recursive: true);

    [Theory]
    [InlineData("/Applications/Wechselrichter-Assistent.app/Contents/MacOS/", "/Applications/Wechselrichter-Assistent.app")]
    [InlineData("/Users/x/Applications/A B.app/Contents/MacOS", "/Users/x/Applications/A B.app")]
    [InlineData("/Volumes/Wechselrichter-Assistent 1.7.0/Wechselrichter-Assistent.app/Contents/MacOS/", null)]
    [InlineData("/private/var/folders/x/AppTranslocation/1-2/d/Wechselrichter-Assistent.app/Contents/MacOS/", null)]
    [InlineData("/home/x/src/WrAssistent.App/bin/Debug/net10.0/", null)]
    public void Ersetzen_laesst_sich_nur_eine_installierte_App(string programmordner, string? erwartet) =>
        Assert.Equal(erwartet, Mactausch.App(programmordner));

    [Fact]
    public async Task Ist_die_App_zu_ersetzt_das_Skript_sie_und_oeffnet_die_neue()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        BaueApp(App, "alt");
        BaueDmg("neu");
        using var laeuft = Process.Start("/bin/sleep", "600");
        // So hält auch die App das geprüfte DMG fest.
        using (new FileStream(Dmg, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Mactausch.Starte(Dmg, App, laeuft.Id);
        }

        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Assert.Equal("alt", Stand());

        laeuft.Kill();
        await laeuft.WaitForExitAsync(TestContext.Current.CancellationToken);
        await Warte(() => File.Exists(Path.Combine(_ordner, "geoeffnet-neu")));
        Assert.Equal("neu", Stand());
        await Warte(() => Directory.GetFileSystemEntries(Path.GetDirectoryName(App)!).Length == 1);
    }

    [Theory]
    [InlineData("andere Kennung")]
    [InlineData("verändert")]
    [InlineData("kein DMG")]
    public async Task Stimmt_im_DMG_etwas_nicht_bleibt_alles_wie_es_war(string was)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        BaueApp(App, "alt");
        if (was == "kein DMG")
        {
            File.WriteAllText(Dmg, "x");
        }
        else
        {
            BaueDmg("neu", was == "andere Kennung" ? "io.github.guykru.anders" : Kennung, was == "verändert");
        }

        await Assert.ThrowsAsync<IOException>(() => Mactausch.Starte(Dmg, App, Environment.ProcessId));

        Assert.Equal("alt", Stand());
        Assert.Equal([App], Directory.GetFileSystemEntries(Path.GetDirectoryName(App)!));
    }

    private string Stand() => File.ReadAllText(Path.Combine(App, "Contents", "Resources", "stand"));

    private void BaueApp(string app, string stand, string kennung = Kennung)
    {
        Directory.CreateDirectory(Path.Combine(app, "Contents", "MacOS"));
        Directory.CreateDirectory(Path.Combine(app, "Contents", "Resources"));
        File.WriteAllText(Path.Combine(app, "Contents", "Resources", "stand"), stand);
        File.WriteAllText(Path.Combine(app, "Contents", "Info.plist"), $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0"><dict>
              <key>CFBundleIdentifier</key><string>{kennung}</string>
              <key>CFBundleExecutable</key><string>start</string>
              <key>CFBundlePackageType</key><string>APPL</string>
              <key>LSUIElement</key><true/>
            </dict></plist>
            """);
        var start = Path.Combine(app, "Contents", "MacOS", "start");
        File.WriteAllText(start, $"#!/bin/bash\ntouch '{_ordner}/geoeffnet-{stand}'\n");
        Rufe("/bin/chmod", "+x", start);
        Rufe("/usr/bin/codesign", "--force", "--deep", "--sign", "-", app);
    }

    private void BaueDmg(string stand, string kennung = Kennung, bool veraendert = false)
    {
        var quelle = Path.Combine(_ordner, "dmg");
        var app = Path.Combine(quelle, "Attrappe.app");
        BaueApp(app, stand, kennung);
        if (veraendert)
        {
            File.AppendAllText(Path.Combine(app, "Contents", "Resources", "stand"), "!");
        }

        Rufe("/usr/bin/hdiutil", "create", "-srcfolder", quelle, "-fs", "HFS+", "-format", "UDZO", Dmg);
    }

    private static void Rufe(string programm, params string[] angaben)
    {
        using var lauf = Process.Start(new ProcessStartInfo(programm, angaben) { RedirectStandardOutput = true })!;
        lauf.StandardOutput.ReadToEnd();
        lauf.WaitForExit();
        Assert.Equal(0, lauf.ExitCode);
    }

    private static async Task Warte(Func<bool> bis)
    {
        for (var i = 0; i < 100 && !bis(); i++)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        Assert.True(bis());
    }
}
