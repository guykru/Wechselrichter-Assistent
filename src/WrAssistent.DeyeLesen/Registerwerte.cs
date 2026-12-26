namespace WrAssistent.DeyeLesen;

internal static class Registerwerte
{
    public static bool Lies(this IReadOnlyDictionary<ushort, ushort> register, ushort start, int anzahl,
        out ushort[] werte)
    {
        werte = new ushort[anzahl];
        for (var i = 0; i < anzahl; i++)
        {
            if (!register.TryGetValue((ushort)(start + i), out werte[i]))
            {
                return false;
            }
        }

        return true;
    }

    // Niedriges Wort zuerst.
    public static uint? Doppelwort(this IReadOnlyDictionary<ushort, ushort> register, ushort tief, ushort hoch) =>
        register.TryGetValue(tief, out var t) && register.TryGetValue(hoch, out var h)
            ? t | ((uint)h << 16)
            : null;
}
