using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein gemerkter Wert in der Liste auf der Seite «Anlage».</summary>
public sealed record GemerkterWert(string Titel, string Text, IRelayCommand Loesche)
{
    public string LoeschName => $"{Titel} löschen, {Text}";
}

/// <summary>
/// Was der Installateur selbst eingestellt hat, wo die Regeln keinen Wert haben. Vorgeschlagen wird es nur für
/// genau dieselbe Kombination, und ein Sollwert wird es dadurch nie.
/// </summary>
public static class Vorgabewerte
{
    /// <summary>Offen, weil es zu Modell und Batterie keine Regel gibt. Andere offene Werte gelten je Anlage.</summary>
    public static bool Passt(Sollwert? soll) =>
        soll is not null && (soll.Wert is null || soll.Status == RegelStatus.Offen)
        && (soll.Id.StartsWith("batterie.", StringComparison.Ordinal)
            || soll.Id.StartsWith("netzladung.strom.", StringComparison.Ordinal));

    /// <summary>Die gemerkten Werte für diese Eckdaten, nach Sollwert. Nur zu Werten, die offen sind.</summary>
    public static IReadOnlyDictionary<string, Vorgabe> Lies(Dienste dienste, Eckdaten e, Sollwertsatz satz)
    {
        var offen = satz.Werte.Where(Passt).Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        return offen.Count == 0 ? new Dictionary<string, Vorgabe>()
            : dienste.Vorgaben.Alle().Where(v => (v.ModellId, v.BatterieId, v.Module) == (e.ModellId, e.BatterieId, e.Module)
                    && offen.Contains(v.SollwertId))
                .ToDictionary(v => v.SollwertId, StringComparer.Ordinal);
    }

    // «Gemerkt» und nicht «eingestellt»: Unter «Einstellungen» lässt er sich ändern, ohne dass ein Gerät dabei war.
    public static string Text(Vorgabe v, string? einheit) =>
        $"Dein gemerkter Wert vom {Tag(v)}: {Anzeige.Wert(v.Wert, einheit)}";

    public static IReadOnlyList<GemerkterWert> Liste(IHerstellerModul modul, IReadOnlyList<Vorgabe> alle, Action<Vorgabe> loesche) =>
        [.. alle.Select(v =>
        {
            var (titel, text) = Beschreibe(modul, v);
            return new GemerkterWert(titel, text, new RelayCommand(() => loesche(v)));
        })];

    /// <summary>«Max A Charge: 180 A» und wofür es gilt.</summary>
    public static (string Titel, string Text) Beschreibe(IHerstellerModul modul, Vorgabe v)
    {
        var e = Eckdaten(v);
        var einheit = Auswahl.Berechne(modul, e).Werte.FirstOrDefault(w => w.Id == v.SollwertId)?.Einheit;
        var fall = string.Join(", ", new[] { Anzeige.Geraet(modul, e), Anzeige.Module(modul, e) }.Where(t => t.Length > 0));
        return ($"{Sollwerttabelle.Name(v.SollwertId, Auswahl.Schritte(modul, e))}: {Anzeige.Wert(v.Wert, einheit)}",
            $"{fall}, gemerkt am {Tag(v)}");
    }

    public static Eckdaten Eckdaten(Vorgabe v) =>
        Auswahl.Leer with { ModellId = v.ModellId, BatterieId = v.BatterieId, Module = v.Module };

    private static string Tag(Vorgabe v) => v.Zeit.ToLocalTime().ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
