using System.Text.Json;

namespace WrAssistent.Daten;

/// <summary>Was über dem Protokoll steht. Alles ist freiwillig.</summary>
/// <param name="Adresse">Mehrere Zeilen sind möglich.</param>
/// <param name="Logo">Ein PNG aus <see cref="Firmenlogo"/>.</param>
public sealed record Firma(string Name, string Adresse, string Telefon, byte[]? Logo)
{
    public static readonly Firma Leer = new("", "", "", null);

    public bool IstLeer => Logo is null && string.IsNullOrWhiteSpace(Name + Adresse + Telefon);
}

/// <summary>Die Firmendaten des Installateurs. Sie liegen in der Datenbank und damit in jeder Sicherung.</summary>
public class FirmaSpeicher(Datenbank db)
{
    private const string Schluessel = "firma";

    private readonly Einstellungen _einstellungen = new(db);

    /// <summary>Was sich nicht lesen lässt, gilt als leer: Am Briefkopf darf kein Protokoll scheitern.</summary>
    public Firma Lies()
    {
        try
        {
            return _einstellungen.Lies(Schluessel) is { } text && JsonSerializer.Deserialize<Firma>(text) is { } f
                ? new Firma(f.Name ?? "", f.Adresse ?? "", f.Telefon ?? "", f.Logo)
                : Firma.Leer;
        }
        catch (JsonException)
        {
            return Firma.Leer;
        }
    }

    public void Speichere(Firma firma) => _einstellungen.Setze(Schluessel, JsonSerializer.Serialize(firma));
}
