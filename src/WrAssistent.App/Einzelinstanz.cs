namespace WrAssistent.App;

/// <summary>
/// Hält fest, dass die App läuft. Zwei Fenster auf derselben Datenbank würden sich gegenseitig
/// Eingaben überschreiben. Ein zweiter Start holt unter Windows das laufende Fenster nach vorn.
/// </summary>
public sealed class Einzelinstanz : IDisposable
{
    private readonly Mutex _sperre;
    private readonly EventWaitHandle? _signal;
    private RegisteredWaitHandle? _warten;

    private Einzelinstanz(Mutex sperre, EventWaitHandle? signal)
    {
        _sperre = sperre;
        _signal = signal;
    }

    /// <summary>Null, wenn die App schon läuft. Freigeben muss derselbe Thread.</summary>
    public static Einzelinstanz? Beanspruche(string name)
    {
        var sperre = new Mutex(initiallyOwned: false, $@"Local\{name}");
        bool frei;
        try
        {
            frei = sperre.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            // Die letzte Instanz ist abgestürzt. Die Sperre gehört jetzt uns.
            frei = true;
        }

        // Benannte Ereignisse gibt es nur unter Windows.
        var signal = OperatingSystem.IsWindows()
            ? new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}-zeigen")
            : null;
        if (frei)
        {
            return new Einzelinstanz(sperre, signal);
        }

        signal?.Set();
        signal?.Dispose();
        sperre.Dispose();
        return null;
    }

    /// <summary>Ruft bei jedem weiteren Startversuch auf, in einem fremden Thread.</summary>
    public void BeiWeiteremStart(Action zeigen)
    {
        if (_signal is not null)
        {
            _warten = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => zeigen(), null,
                Timeout.Infinite, executeOnlyOnce: false);
        }
    }

    public void Dispose()
    {
        _warten?.Unregister(null);
        _signal?.Dispose();
        _sperre.ReleaseMutex();
        _sperre.Dispose();
    }
}
