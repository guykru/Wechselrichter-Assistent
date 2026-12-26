using System.Text.Json;
using System.Text.Json.Serialization;
using WrAssistent.Kern;

namespace WrAssistent.DeyeLesen;

public enum Deutung { Zahl, Auswahl, Bits, Adresse }

// Woher ein Lesewert kommt. Anzahl über 1: gleiche Einstellung mehrfach, z. B. sechs Nutzungszeiten.
public sealed record Registereintrag(string Id, ushort Start, ushort Anzahl, Deutung Deutung, Quelle Quelle,
    string Status, string? Einheit = null, ushort Maske = 0xFFFF, int FaktorHochvolt = 1,
    IReadOnlyDictionary<string, string>? Auswahl = null)
{
    [JsonIgnore]
    public RegelStatus Bestaetigung => Status switch
    {
        "offen" => RegelStatus.Offen,
        "bestätigt" => RegelStatus.Bestaetigt,
        _ => throw new InvalidDataException($"{Id}: Unbekannter Status «{Status}»."),
    };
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
