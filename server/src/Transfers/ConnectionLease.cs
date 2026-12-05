namespace Cinegram.Transfers;

/// <summary>
/// Connections rented from a <see cref="ConnectionPool{TConnection}"/>, held exclusively until disposed.
/// </summary>
public sealed class ConnectionLease<TConnection> : IDisposable where TConnection : class, IDisposable
{
    private readonly ConnectionPool<TConnection> _pool;
    private readonly HashSet<TConnection> _broken = new(ReferenceEqualityComparer.Instance);
    private int _returned;

    internal ConnectionLease(ConnectionPool<TConnection> pool, IReadOnlyList<TConnection> connections)
    {
        _pool = pool;
        Connections = connections;
    }

    public IReadOnlyList<TConnection> Connections { get; }

    /// <summary>
    /// Flags a connection that failed, so it is closed on return and a fresh one is opened the next
    /// time one is needed.
    /// </summary>
    public void MarkBroken(TConnection connection)
    {
        lock (_broken)
            _broken.Add(connection);
    }

    /// <summary>Gives the healthy connections back to the pool and closes the broken ones.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _returned, 1) != 0)
            return;

        HashSet<TConnection> broken;
        lock (_broken)
            broken = new HashSet<TConnection>(_broken, ReferenceEqualityComparer.Instance);
        _pool.Return(Connections, broken);
    }
}
