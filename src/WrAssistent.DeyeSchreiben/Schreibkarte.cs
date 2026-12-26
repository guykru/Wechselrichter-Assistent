using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WrAssistent.Kern;

namespace WrAssistent.DeyeSchreiben;

public enum Freigabestand { ImTest, Frei }

public enum Stromart { Laden, Entladen }

/// <summary>Eine schreibbare Einstellung.</summary>
/// <param name="Maske">Nur diese Bits ändert die App, die übrigen bleiben.</param>
/// <param name="Max">Null bei Strömen, dort gilt die Stromgrenze von Batterie und Wechselrichter.</param>
/// <param name="Texte">Wert der Regeln und die Zahl dazu. Ohne sie ist der Wert selbst eine Zahl.</param>
/// <param name="RestMussNullSein">Steht ausserhalb der Maske etwas, ist das Register anders belegt als bekannt.</param>
public sealed record Schreibeintrag(string Id, ushort Start, ushort Anzahl, int Min, IReadOnlyList<Quelle> Quellen,
    int? Max = null, Stromart? Strom = null, string? Einheit = null, ushort Maske = 0xFFFF,
    IReadOnlyDictionary<string, int>? Texte = null, bool RestMussNullSein = false)
{
    /// <summary>Die Rohwerte so, wie sie der Installateur liest.</summary>
    public string Text(IReadOnlyList<ushort> roh)
    {
        var texte = roh.Select(r => Text(r & Maske)).Distinct().ToList();
        return texte.Count == 1 ? texte[0]
            : Texte is null ? string.Join(", ", roh.Select(r => Text(r & Maske)))
            : "nicht alle ein";
    }

    /// <summary>Der eine Wert im Format der Regeln, null wenn die Register verschieden sind oder etwas Unbekanntes
    /// darin steht.</summary>
    public string? Regelwert(IReadOnlyList<ushort> roh)
    {
        var werte = roh.Select(r => r & Maske).Distinct().ToList();
        return werte.Count != 1 ? null
            : Texte is null ? werte[0].ToString(CultureInfo.InvariantCulture)
            : Texte.FirstOrDefault(t => t.Value == werte[0]).Key;
    }

    private string Text(int wert) => Texte is null
        ? $"{wert.ToString(CultureInfo.InvariantCulture)} {Einheit}".TrimEnd()
        : Texte.FirstOrDefault(t => t.Value == wert).Key ?? (Texte.ContainsKey("alle ein") ? "nicht alle ein" : $"unbekannt ({wert})");
}

/// <summary>Was für ein Modell geschrieben werden darf.</summary>
/// <param name="Protokoll">Protokollversion, mit der getestet wurde, z. B. «1.5». Im Test noch unbekannt.</param>
public sealed record Modellfreigabe
{
    public Modellfreigabe(string modellId, string? protokoll, Freigabestand stand, IReadOnlyList<string> sollwertIds,
        string beleg)
    {
        if (stand == Freigabestand.Frei && string.IsNullOrWhiteSpace(protokoll))
        {
            throw new InvalidDataException($"{modellId}: Eine Freigabe braucht die getestete Protokollversion.");
        }

        (ModellId, Protokoll, Stand, SollwertIds, Beleg) = (modellId, protokoll, stand, sollwertIds, beleg);
    }

    public string ModellId { get; }

    public string? Protokoll { get; }

    public Freigabestand Stand { get; }

    public IReadOnlyList<string> SollwertIds { get; }

    public string Beleg { get; }
}

/// <summary>Empfohlener Strom je Modul laut Datenblatt, für genau diese Bezeichnung auf dem Typenschild.</summary>
public sealed record Batteriegrenze(string Typenschild, string BatterieId, int LadenJeModulA, int EntladenJeModulA,
    Quelle Quelle);

public sealed record Schreibkarte(string Version, IReadOnlyList<Schreibeintrag> Register,
    IReadOnlyList<Modellfreigabe> Freigaben, IReadOnlyList<Batteriegrenze> Batterien)
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public static Schreibkarte Eingebettet { get; } = Lade();

    private static Schreibkarte Lade()
    {
        using var strom = typeof(Schreibkarte).Assembly.GetManifestResourceStream("deye-schreiben.json")
            ?? throw new InvalidDataException("Die eingebettete Schreibkarte fehlt.");
        return JsonSerializer.Deserialize<Schreibkarte>(strom, Format)
            ?? throw new InvalidDataException("Die eingebettete Schreibkarte ist leer.");
    }
}
