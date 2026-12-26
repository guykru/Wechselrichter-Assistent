namespace WrAssistent.App.AnsichtModelle;

/// <summary>Erkennt an der Seriennummer, ob das Gerät zu einer anderen Anlage gehört.</summary>
internal static class Seriennummern
{
    /// <summary>Null, wenn die Nummern gleich sind oder eine davon fehlt.</summary>
    public static string? Warnung(string anlage, string geraet)
    {
        (anlage, geraet) = (anlage.Trim(), geraet.Trim());
        return anlage.Length == 0 || geraet.Length == 0 || anlage.Equals(geraet, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"Dieses Gerät gehört vielleicht zu einer anderen Anlage. Es meldet die Seriennummer {geraet}, "
                + $"bei der Anlage steht {anlage}.";
    }
}
