using System.Globalization;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Merkt, bei welchem Modell der Installateur einen Schritt am Display verglichen hat: Menü, Seite und Felder
/// heissen dort so wie in der App. Die Regeln selbst bleiben, wie sie sind. Heisst etwas in neuen Regeln anders,
/// gilt die Bestätigung nicht mehr.
/// </summary>
public sealed class Menuenamen(Einstellungen einstellungen)
{
    private const char Trenner = '\n';

    /// <summary>Wann dieser Schritt für dieses Modell bestätigt wurde, sonst null.</summary>
    public DateTimeOffset? BestaetigtAm(string modellId, Schritt schritt)
    {
        var teile = einstellungen.Lies(Schluessel(modellId, schritt))?.Split(Trenner, 2);
        return teile is [var zeit, var namen] && namen == Namen(schritt)
            && DateTimeOffset.TryParseExact(zeit, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
                out var am)
            ? am
            : null;
    }

    public void Bestaetige(string modellId, Schritt schritt, DateTimeOffset zeit) => einstellungen.Setze(
        Schluessel(modellId, schritt), zeit.ToString("O", CultureInfo.InvariantCulture) + Trenner + Namen(schritt));

    public void NimmZurueck(string modellId, Schritt schritt) => einstellungen.Setze(Schluessel(modellId, schritt), "");

    /// <summary>Die Schritte, wie sie für dieses Modell gelten: am Display Bestätigtes ist nicht mehr offen.</summary>
    public IReadOnlyList<Schritt> Wende(string modellId, IReadOnlyList<Schritt> schritte) =>
    [
        .. schritte.Select(s => s.MenueStatus == RegelStatus.Offen && BestaetigtAm(modellId, s) is not null
            ? s with { MenueStatus = RegelStatus.Bestaetigt }
            : s),
    ];

    private static string Schluessel(string modellId, Schritt schritt) => $"menuename/{modellId}/{schritt.Id}";

    // Alles, was der Installateur am Display mit der App vergleicht.
    private static string Namen(Schritt schritt) =>
        string.Join('\u001f', new[] { schritt.Menue, schritt.Seite }.Concat(schritt.Felder.Select(f => f.Name)));
}
