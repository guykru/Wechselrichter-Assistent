using WrAssistent.Daten;
using WrAssistent.DeyeLesen;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Wie die Firmware einer Anlage dasteht, das Dringendste zuerst.</summary>
public enum Firmwarelage { UpdatePruefen, OhneVergleich, StimmtUeberein, NichtGelesen }

public sealed record Firmwareurteil(Firmwarelage Lage, string Text);

/// <summary>
/// Vergleicht die gelesene Firmware mit der Version, die Deye laut dem Installateur bestätigt hat. Er kennt nur
/// gleich oder anders: Welche von zwei Versionen neuer ist, weiss die App nicht.
/// </summary>
internal static class Firmwarevergleich
{
    /// <summary>Merkt sich die Firmware des Geräts, wenn es zur Anlage gehört und sie ganz genannt hat.</summary>
    public static void Merke(Dienste dienste, Anlage anlage, Geraet geraet)
    {
        if (geraet is { Version: { } version, ModellId: { } modell }
            && Seriennummern.Warnung(anlage.Seriennummer, geraet.Seriennummer) is null)
        {
            dienste.Firmware.Merke(new Firmwarestand(anlage.Id, modell, geraet.Seriennummer, version.Main, version.Hmi,
                dienste.Jetzt));
        }
    }

    public static Firmwareurteil Beurteile(Anlage anlage, Firmwarestand? stand, IReadOnlyList<Firmwarefreigabe> freigaben)
    {
        if (stand is null)
        {
            return new(Firmwarelage.NichtGelesen, "Noch nicht gelesen");
        }

        if (!Gilt(anlage, stand))
        {
            return new(Firmwarelage.NichtGelesen, "Der gelesene Stand gehört zu einem anderen Gerät. Lies neu.");
        }

        var modell = freigaben.Where(f => f.ModellId == stand.ModellId).ToList();
        var typ = Kern(anlage.Geraetetyp);
        // Die genaue Bezeichnung geht vor. Derselbe Leistungstyp kann aus verschiedenen Geräten bestehen.
        var passend = modell.FirstOrDefault(f => typ.Length > 0 && Kern(f.Geraetetyp) == typ)
            ?? modell.FirstOrDefault(f => Kern(f.Geraetetyp).Length == 0);
        if (passend is null)
        {
            return new(Firmwarelage.OhneVergleich, modell.Count > 0 && typ.Length == 0
                ? "Kein Vergleich: Bei der Anlage fehlt die Bezeichnung laut Typenschild."
                : "Noch keine bestätigte Version eingetragen");
        }

        List<string> anders = [];
        if (passend.Main != stand.Main)
        {
            anders.Add($"MAIN {passend.Main}");
        }

        if (passend.Hmi.Length > 0 && passend.Hmi != stand.Hmi)
        {
            anders.Add($"HMI {passend.Hmi}");
        }

        return anders.Count == 0
            ? new(Firmwarelage.StimmtUeberein, "Stimmt mit der bestätigten Version überein")
            : new(Firmwarelage.UpdatePruefen, $"Update prüfen. Bestätigt ist {string.Join(" und ", anders)}.");
    }

    /// <summary>Gehört der Stand noch zum Gerät, das bei der Anlage steht?</summary>
    public static bool Gilt(Anlage anlage, Firmwarestand stand) =>
        Seriennummern.Warnung(anlage.Seriennummer, stand.Seriennummer) is null;

    // «SUN-12K-SG04LP3-EU» und «sun 12k sg04lp3 eu» meinen dasselbe Gerät.
    private static string Kern(string typ) => string.Concat(typ.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
