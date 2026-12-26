using System.Reflection;
using System.Runtime.Versioning;

namespace WrAssistent.App;

/// <summary>Ob Windows das Laufwerk mit den Daten verschlüsselt.</summary>
public enum Plattenschutz
{
    /// <summary>Windows sagt es nicht. Dann behauptet die App auch nichts.</summary>
    Unbekannt,
    Geschuetzt,
    WirdVerschluesselt,

    /// <summary>Verschlüsselt, aber der Schlüssel liegt offen daneben: angehalten oder noch nicht aktiviert.</summary>
    Ausgesetzt,
    NichtVerschluesselt,
}

public interface IFestplattenschutz
{
    /// <summary>Kann einige Sekunden dauern, darum nie im Oberflächen-Faden. Wirft nicht.</summary>
    Plattenschutz Lies(string ordner);
}

/// <summary>
/// Fragt den Windows-Explorer nach dem Zustand von BitLocker und Geräteverschlüsselung. Der dokumentierte Weg über
/// WMI verlangt Adminrechte, dieser nicht. Er ist nicht dokumentiert: Die Bedeutung der Werte stammt aus einer
/// Messung auf Windows 10 (https://stackoverflow.com/a/47192128). Jeder andere Wert heisst «unbekannt».
/// </summary>
public sealed class Festplattenschutz : IFestplattenschutz
{
    private static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(10);

    public Plattenschutz Lies(string ordner)
    {
        if (!OperatingSystem.IsWindows() || Path.GetPathRoot(Path.GetFullPath(ordner)) is not { Length: > 0 } laufwerk)
        {
            return Plattenschutz.Unbekannt;
        }

        object? wert = null;
        var faden = new Thread(() =>
        {
            try
            {
                wert = OperatingSystem.IsWindows() ? FrageExplorer(laufwerk) : null;
            }
            // Was auch immer der Explorer meldet: Der Zustand ist dann nicht bekannt.
            catch (Exception)
            {
                wert = null;
            }
        }) { IsBackground = true };
        // Die Objekte des Explorers laufen nur in einem solchen Faden.
        faden.SetApartmentState(ApartmentState.STA);
        faden.Start();
        return faden.Join(Wartezeit) ? Deute(wert) : Plattenschutz.Unbekannt;
    }

    internal static Plattenschutz Deute(object? wert) => wert switch
    {
        1 => Plattenschutz.Geschuetzt,
        3 => Plattenschutz.WirdVerschluesselt,
        5 or 8 => Plattenschutz.Ausgesetzt,
        2 or 4 => Plattenschutz.NichtVerschluesselt,
        _ => Plattenschutz.Unbekannt,
    };

    [SupportedOSPlatform("windows")]
    private static object? FrageExplorer(string laufwerk)
    {
        var explorer = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
        var ordner = Rufe(explorer, "NameSpace", BindingFlags.InvokeMethod, laufwerk);
        var selbst = ordner is null ? null : Rufe(ordner, "Self", BindingFlags.GetProperty);
        var wert = selbst is null ? null
            : Rufe(selbst, "ExtendedProperty", BindingFlags.InvokeMethod, "System.Volume.BitLockerProtection");
        return wert is null or DBNull ? null : Convert.ToInt32(wert);
    }

    private static object? Rufe(object ziel, string name, BindingFlags art, params object[] werte) =>
        ziel.GetType().InvokeMember(name, art, null, ziel, werte);
}
