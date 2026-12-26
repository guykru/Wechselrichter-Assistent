using System.Net;
using System.Net.Sockets;

namespace WrAssistent.Verbindung;

// Gemeinsamer Teil beider Protokolle: Verbindung, Frist und Neuaufbau nach einem Fehler.
public abstract class TcpLeser : IRegisterLeser
{
    private readonly IPEndPoint _ziel;
    private readonly TimeSpan _frist;
    private readonly SemaphoreSlim _sperre = new(1, 1);
    private readonly CancellationTokenSource _ende = new();
    private TcpClient? _client;

    private protected TcpLeser(IPAddress ip, int port, TimeSpan frist)
    {
        _ziel = new IPEndPoint(ip, port);
        _frist = frist;
    }

    public async Task<ushort[]> LiesAsync(ushort start, ushort anzahl, CancellationToken ct)
    {
        using var beides = CancellationTokenSource.CreateLinkedTokenSource(ct, _ende.Token);
        try
        {
            await _sperre.WaitAsync(beides.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Geschlossen();
        }

        try
        {
            return await MitFristAsync(async frist =>
            {
                var strom = await StromAsync(frist);
                return await FrageAsync(strom, start, anzahl, frist);
            }, ct);
        }
        finally
        {
            _sperre.Release();
        }
    }

    // Bricht eine laufende Anfrage ab und trennt erst danach. Mehrfaches Schliessen ist erlaubt.
    // Sperre und Abbruchsignal bleiben bestehen, damit spätere Aufrufe sauber abgelehnt werden.
    public async ValueTask DisposeAsync()
    {
        await _ende.CancelAsync();
        await _sperre.WaitAsync();
        try
        {
            Trenne();
        }
        finally
        {
            _sperre.Release();
        }

        GC.SuppressFinalize(this);
    }

    internal Task PruefeVerbindungAsync(CancellationToken ct) =>
        MitFristAsync(async frist => await StromAsync(frist), ct);

    private protected abstract Task<ushort[]> FrageAsync(NetworkStream strom, ushort start, ushort anzahl,
        CancellationToken ct);

    private async Task<NetworkStream> StromAsync(CancellationToken ct)
    {
        if (_client is null)
        {
            var client = new TcpClient(_ziel.AddressFamily) { NoDelay = true };
            try
            {
                await client.ConnectAsync(_ziel, ct);
            }
            catch
            {
                client.Dispose();
                throw;
            }

            _client = client;
        }

        return _client.GetStream();
    }

    // Nach einem Fehler können halbe Antworten in der Leitung stecken. Darum wird getrennt,
    // die nächste Anfrage baut die Verbindung neu auf.
    private async Task<T> MitFristAsync<T>(Func<CancellationToken, Task<T>> arbeit, CancellationToken ct)
    {
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct, _ende.Token);
        frist.CancelAfter(_frist);
        try
        {
            return await arbeit(frist.Token);
        }
        catch (GeraeteFehler)
        {
            throw;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Trenne();
            throw _ende.IsCancellationRequested
                ? Geschlossen()
                : new VerbindungsFehler("Das Gerät antwortet nicht rechtzeitig.");
        }
        catch (Exception e) when (e is IOException or SocketException)
        {
            Trenne();
            throw new VerbindungsFehler("Die Verbindung zum Gerät ist gescheitert oder abgebrochen.", e);
        }
        catch
        {
            Trenne();
            throw;
        }
    }

    private static VerbindungsFehler Geschlossen() => new("Die Verbindung wurde geschlossen.");

    private void Trenne()
    {
        _client?.Dispose();
        _client = null;
    }
}
