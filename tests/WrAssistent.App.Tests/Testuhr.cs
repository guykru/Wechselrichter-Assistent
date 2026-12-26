using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

// Steht am 15. Juni 2026 um 12:00, bis der Test sie stellt.
public sealed class Testuhr : TimeProvider
{
    private DateTimeOffset _zeit = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone { get; } =
        TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test");

    public override DateTimeOffset GetUtcNow() => _zeit;

    public void Vor(TimeSpan dauer) => _zeit += dauer;
}

public sealed class Testtresor : IPasswortTresor
{
    public string? Passwort { get; set; }

    public bool Defekt { get; set; }

    public void Merke(string passwort) =>
        Passwort = Defekt ? throw new System.Security.Cryptography.CryptographicException("Test") : passwort;

    public string? Lies() => Passwort;
}
