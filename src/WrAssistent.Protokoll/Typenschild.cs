namespace WrAssistent.Protokoll;

/// <summary>
/// Fotos der Typenschilder liegen im Fotospeicher unter diesen Kennungen statt bei einem Schritt. Kein Schritt
/// darf so heissen.
/// </summary>
public static class Typenschild
{
    public const string Wechselrichter = "typenschild-wechselrichter";
    public const string Batterie = "typenschild-batterie";

    /// <summary>Null, wenn es kein Typenschild ist.</summary>
    public static string? Name(string id) => id switch
    {
        Wechselrichter => "Typenschild Wechselrichter",
        Batterie => "Typenschild Batterie",
        _ => null,
    };
}
