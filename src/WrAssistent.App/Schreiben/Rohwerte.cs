namespace WrAssistent.App.Schreiben;

/// <summary>Registerinhalte zum Vergleichen, so wie sie auch im Testbericht stehen.</summary>
internal static class Rohwerte
{
    /// <param name="staende">Was fehlt, wird weggelassen.</param>
    public static string Text(ushort start, params (string Name, IReadOnlyList<ushort>? Werte)[] staende)
    {
        var anzahl = staende[0].Werte!.Count;
        return (anzahl == 1 ? $"Rohwert in Register {start}: " : $"Rohwerte in Register {start} bis {start + anzahl - 1}: ")
            + string.Join(", ", staende.Where(s => s.Werte is not null).Select(s => $"{s.Name} {string.Join(' ', s.Werte!)}")) + ".";
    }
}
