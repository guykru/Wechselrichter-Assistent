namespace WrAssistent.Cloud;

public enum Cloudanbieter { Deye, Solarman }

/// <summary>Was der Installateur zum Anmelden eingibt.</summary>
/// <param name="Benutzer">E-Mail oder Benutzername.</param>
public sealed record Cloudanmeldung(string AppId, string AppSecret, string Benutzer, string Passwort)
{
    // Ein Record schreibt sonst alle Felder in Fehlertexte und Protokolle.
    public override string ToString() => nameof(Cloudanmeldung);
}

/// <summary>Ein Geschäftskonto, zu dem der Benutzer gehört.</summary>
public sealed record Cloudfirma(long Id, string Name);

/// <summary>Eine gültige Anmeldung, ohne Passwort.</summary>
/// <param name="Firma">Null: Der Benutzer sieht nur seine privaten Anlagen.</param>
/// <param name="KontoId">Nummer des Benutzers, Solarman verlangt sie bei jeder Abfrage.</param>
public sealed record Cloudsitzung(string Token, DateTimeOffset Ablauf, Cloudfirma? Firma, long? KontoId)
{
    public override string ToString() => nameof(Cloudsitzung);
}

/// <summary>Entweder eine Sitzung oder die Firmen, unter denen zu wählen ist.</summary>
public sealed record Cloudantwort(Cloudsitzung? Sitzung, IReadOnlyList<Cloudfirma> Firmen);

public enum Cloudzustand { Unbekannt, Verbunden, TeilweiseOffline, Offline, OhneGeraet }

/// <summary>Eine Anlage, wie die Cloud sie meldet. Was fehlt, ist leer oder null.</summary>
/// <param name="Solarleistung">So wie gemeldet. Die Einheit nennt keine der beiden Dokumentationen.</param>
/// <param name="Ladestand">In Prozent.</param>
/// <param name="Stand">Von wann die Werte sind.</param>
public sealed record Cloudanlage(long Id, string Name, string Eigentuemer, string Telefon, string Adresse,
    double? Solarleistung, double? Ladestand, Cloudzustand Zustand, DateTimeOffset? Stand);

/// <summary>Die Abfrage ging nicht. Die Meldung ist für den Installateur.</summary>
/// <param name="neuAnmelden">Die Anmeldung gilt nicht mehr.</param>
public sealed class CloudFehler(string meldung, bool neuAnmelden = false, Exception? grund = null)
    : Exception(meldung, grund)
{
    public bool NeuAnmelden { get; } = neuAnmelden;
}

/// <summary>Liest aus einem Konto bei Deye Cloud oder Solarman. Ändern kann sie dort nichts.</summary>
public interface ICloudzugang
{
    Cloudanbieter Anbieter { get; }

    /// <param name="firma">Null beim ersten Mal. Gehört der Benutzer zu mehreren, kommen sie zur Auswahl zurück.</param>
    Task<Cloudantwort> MeldeAn(Cloudanmeldung anmeldung, Cloudfirma? firma, CancellationToken ende);

    Task<IReadOnlyList<Cloudanlage>> Anlagen(Cloudsitzung sitzung, CancellationToken ende);

    /// <summary>Die Seriennummern der Wechselrichter einer Anlage.</summary>
    Task<IReadOnlyList<string>> Wechselrichter(Cloudsitzung sitzung, long anlageId, CancellationToken ende);
}
