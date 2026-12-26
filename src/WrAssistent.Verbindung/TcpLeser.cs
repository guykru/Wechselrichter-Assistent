using System.Net;
using System.Net.Sockets;

namespace WrAssistent.Verbindung;

// Gemeinsamer Teil beider Protokolle: Verbindung, Frist und Neuaufbau nach einem Fehler.
public abstract class TcpLeser : IRegisterLeser
{
    private readonly IPEndPoint _ziel;
    private readonly TimeSpan _frist;
    private readonly SemaphoreSlim _sperre = new(1, 1);
    private TcpClient? _client;

    private protected TcpLeser(IPAddress ip, int port, TimeSpan frist)
    {
        _ziel = new IPEndPoint(ip, port);
        _frist = frist;
    }

    public async Task<ushort[]> LiesAsync(ushort start, ushort anzahl, CancellationToken ct)
    {
        await _sperre.WaitAsync(ct);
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

    public ValueTask DisposeAsync()
    {
        Trenne();
        _sperre.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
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
        using var frist = CancellationTokenSource.CreateLinkedTokenSource(ct);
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
            throw new VerbindungsFehler("Das Gerät antwortet nicht rechtzeitig.");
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

    private void Trenne()
    {
        _client?.Dispose();
        _client = null;
    }
}
