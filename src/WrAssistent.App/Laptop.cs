using System.Text.Json;
using System.Text.Json.Serialization;
using WrAssistent.Protokoll;

namespace WrAssistent.App;

public enum Schriftgroesse { Normal, Gross, SehrGross }

/// <summary>Was zu diesem Rechner gehört und nicht zu den Kunden.</summary>
/// <param name="PdfOrdner">Null: Die App fragt bei jedem PDF nach dem Ort.</param>
public sealed record Laptopwerte(bool Dunkel = false, Schriftgroesse Schrift = Schriftgroesse.Normal,
    string? PdfOrdner = null, Dateinamenform Namensform = Dateinamenform.Art)
{
    /// <summary>Um so viel ist die ganze Oberfläche vergrössert.</summary>
    [JsonIgnore]
    public double Faktor => Schrift switch
    {
        Schriftgroesse.Gross => 1.15,
        Schriftgroesse.SehrGross => 1.3,
        _ => 1,
    };
}

/// <summary>
/// Liest und schreibt «laptop.json» neben der Datenbank. In der Datenbank stünden die Werte auch im Backup, und
/// der nächste Laptop hat einen anderen Bildschirm und andere Ordner.
/// </summary>
public sealed class Laptop(string datenordner)
{
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    private string Pfad => Path.Combine(datenordner, "laptop.json");

    /// <summary>Was fehlt oder unlesbar ist, gilt wie frisch installiert. Daran darf kein Start scheitern.</summary>
    public Laptopwerte Lies()
    {
        try
        {
            return JsonSerializer.Deserialize<Laptopwerte>(File.ReadAllText(Pfad), Format) ?? new Laptopwerte();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Laptopwerte();
        }
    }

    public void Speichere(Laptopwerte werte) =>
        Dateiablage.Schreibe(Pfad, strom => JsonSerializer.Serialize(strom, werte, Format));
}
