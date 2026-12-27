using WrAssistent.DeyeSchreiben;

namespace WrAssistent.App.Schreiben;

/// <summary>Registerinhalte zum Vergleichen, so wie sie auch im Testbericht stehen.</summary>
internal static class Rohwerte
{
    /// <summary>Null, wenn eines der Register fehlt.</summary>
    public static IReadOnlyList<ushort>? Lies(IReadOnlyDictionary<ushort, ushort> register, Schreibeintrag eintrag)
    {
        var werte = new ushort[eintrag.Anzahl];
        for (var i = 0; i < werte.Length; i++)
        {
            if (!register.TryGetValue((ushort)(eintrag.Start + i), out werte[i]))
            {
                return null;
            }
        }

        return werte;
    }

    /// <param name="staende">Was fehlt, wird weggelassen.</param>
    public static string Text(ushort start, params (string Name, IReadOnlyList<ushort>? Werte)[] staende)
    {
        var anzahl = staende[0].Werte!.Count;
        return (anzahl == 1 ? $"Rohwert in Register {start}: " : $"Rohwerte in Register {start} bis {start + anzahl - 1}: ")
            + string.Join(", ", staende.Where(s => s.Werte is not null).Select(s => $"{s.Name} {string.Join(' ', s.Werte!)}")) + ".";
    }
}
