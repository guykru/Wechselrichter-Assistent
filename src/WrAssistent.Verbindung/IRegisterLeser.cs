namespace WrAssistent.Verbindung;

// Liest Einstellungen aus einem Gerät. Schreiben ist hier bewusst nicht vorgesehen.
public interface IRegisterLeser : IAsyncDisposable
{
    Task<ushort[]> LiesAsync(ushort start, ushort anzahl, CancellationToken ct);
}

public class VerbindungsFehler(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

// Das Gerät hat geantwortet, aber die Anfrage abgelehnt.
public sealed class GeraeteFehler(byte code)
    : VerbindungsFehler($"Das Gerät lehnt die Anfrage ab (Modbus-Fehler {code}).")
{
    public byte Code { get; } = code;
}
