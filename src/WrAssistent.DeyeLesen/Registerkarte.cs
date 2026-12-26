using System.Text.Json;
using System.Text.Json.Serialization;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

public enum Deutung { Zahl, Auswahl, Bits, Adresse }

// Woher ein Lesewert kommt. Anzahl über 1: gleiche Einstellung mehrfach, z. B. sechs Nutzungszeiten.
public sealed record Registereintrag(string Id, ushort Start, ushort Anzahl, Deutung Deutung, Quelle Quelle,
    string? Einheit = null, ushort Maske = 0xFFFF, int FaktorHochvolt = 1,
    IReadOnlyDictionary<string, string>? Auswahl = null, IReadOnlyDictionary<string, Quelle>? BestaetigtFuer = null)
{
    /// <summary>«Offen», bis der Wert am Display genau dieses Modells verglichen ist.</summary>
    public RegelStatus Bestaetigung(string modellId) =>
        BestaetigtFuer?.ContainsKey(modellId) == true ? RegelStatus.Bestaetigt : RegelStatus.Offen;
}

public sealed record Registerkarte(string Version, IReadOnlyList<Registereintrag> Register,
    IReadOnlyList<string> VonHand)
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static Registerkarte Eingebettet { get; } = Lade();

    private static Registerkarte Lade()
    {
        using var strom = typeof(Registerkarte).Assembly.GetManifestResourceStream("deye-register.json")
            ?? throw new InvalidDataException("Die eingebettete Registerkarte fehlt.");
        return JsonSerializer.Deserialize<Registerkarte>(strom, Format)
            ?? throw new InvalidDataException("Die eingebettete Registerkarte ist leer.");
    }
}
