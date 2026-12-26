namespace WrAssistent.Verbindung;

// Liest Einstellungen aus einem Gerät. Schreiben ist hier bewusst nicht vorgesehen.
public interface IRegisterLeser : IAsyncDisposable
{
    Task<ushort[]> LiesAsync(ushort start, ushort anzahl, CancellationToken ct);
}

public class VerbindungsFehler(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

// Port 8899 ist offen, aber ohne die Seriennummer des Loggers antwortet er nicht.
public sealed class SeriennummerFehlt() : VerbindungsFehler("Für diesen Logger braucht es seine Seriennummer.");

// Das Gerät hat geantwortet, aber die Anfrage abgelehnt.
public sealed class GeraeteFehler(byte code)
    : VerbindungsFehler($"Das Gerät lehnt die Anfrage ab (Modbus-Fehler {code}).")
{
    public byte Code { get; } = code;
}
