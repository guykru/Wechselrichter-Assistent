using WrAssistent.Verbindung;

namespace WrAssistent.DeyeSchreiben;

/// <summary>Der Befehl ist hinausgegangen, eine gültige Antwort fehlt. Ob er wirkte, ist nicht bekannt.</summary>
public sealed class SchreibenUngewiss(Exception ursache)
    : VerbindungsFehler($"Gesendet, aber ohne gültige Antwort: {ursache.Message}", ursache);

/// <summary>
/// Sendet einen Schreibbefehl, genau einmal, nur für die erlaubten Register und nur über die schon
/// offene Verbindung. Wiederholt wird nie.
/// </summary>
internal sealed class Registerschreiber(TcpLeser verbindung, IReadOnlySet<ushort> erlaubt)
{
    /// <param name="ct">Wirkt nur, bis gesendet wird. Danach gilt allein die Frist der Verbindung.</param>
    /// <exception cref="GeraeteFehler">Das Gerät hat den Befehl abgelehnt.</exception>
    /// <exception cref="SchreibenUngewiss"/>
    /// <exception cref="VerbindungsFehler">Es wurde nichts gesendet.</exception>
    public async Task SchreibeAsync(ushort start, IReadOnlyList<ushort> werte, CancellationToken ct)
    {
        var pdu = Schreibrahmen.Pdu(start, werte);
        for (var i = 0; i < werte.Count; i++)
        {
            if (!erlaubt.Contains((ushort)(start + i)))
            {
                throw new InvalidOperationException($"Register {start + i} darf die App nicht schreiben.");
            }
        }

        var sperre = new Lock();
        var gesendet = false;
        using var vorDemSenden = new CancellationTokenSource();
        using var anmeldung = ct.Register(() =>
        {
            lock (sperre)
            {
                if (!gesendet)
                {
                    vorDemSenden.Cancel();
                }
            }
        });

        try
        {
            await verbindung.TauscheAsync(pdu, Schreibrahmen.AntwortLaenge, antwort =>
            {
                Schreibrahmen.PruefeAntwort(antwort, start, (ushort)werte.Count);
                return true;
            }, vorDemSenden.Token, () =>
            {
                lock (sperre)
                {
                    vorDemSenden.Token.ThrowIfCancellationRequested();
                    gesendet = true;
                }
            }, nurOffen: true);
        }
        catch (Exception e) when (gesendet && e is not GeraeteFehler)
        {
            throw new SchreibenUngewiss(e);
        }
    }
}
