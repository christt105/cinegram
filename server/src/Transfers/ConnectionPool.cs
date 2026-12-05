using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>
/// Keeps a few extra connections open between downloads instead of opening fresh ones for every file.
/// </summary>
/// <remarks>
/// A connection is only ever reopened when it broke or sat unused for longer than the idle timeout,
/// so a run of many files reuses the same connections from the first file to the last.
/// Connections are rented in leases: a lease holds them exclusively until it is disposed, and a
/// renter that finds the idle ones taken simply opens its own, so concurrent downloads never wait
/// on each other. At most <c>capacity</c> connections are kept idle; the rest are closed on return.
/// </remarks>
public sealed class ConnectionPool<TConnection> : IDisposable where TConnection : class, IDisposable
{
    private readonly Func<int, Task<TConnection>> _open;
    private readonly int _capacity;
    private readonly TimeSpan _idleTimeout;
    private readonly List<TConnection> _idle = new();
    private readonly object _gate = new();
    private readonly Timer _idleTimer;
    private int _leases;
    private int _opened;
    private bool _disposed;

    /// <param name="open">
    /// Opens a connection, given its sequence number for logging. A failure stops the rent that
    /// asked for it, which then goes on with the connections it already has.
    /// </param>
    /// <param name="capacity">How many connections to keep open while nobody is using them.</param>
    /// <param name="idleTimeout">How long unused connections stay open after the last lease ends.</param>
    public ConnectionPool(Func<int, Task<TConnection>> open, int capacity, TimeSpan idleTimeout)
    {
        if (capacity < 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity cannot be negative.");
        if (idleTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(idleTimeout), "Idle timeout must be positive.");

        _open = open;
        _capacity = capacity;
        _idleTimeout = idleTimeout;
        _idleTimer = new Timer(_ => CloseIdle(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>How many connections are open and waiting for the next lease.</summary>
    public int IdleCount
    {
        get { lock (_gate) return _idle.Count; }
    }

    /// <summary>
    /// Rents up to <paramref name="count"/> connections, reusing idle ones first and opening the
    /// rest. Returns fewer, possibly none, when a connection cannot be opened or the pool is closed.
    /// </summary>
    public async Task<ConnectionLease<TConnection>> RentAsync(int count)
    {
        var rented = new List<TConnection>(Math.Max(count, 0));
        lock (_gate)
        {
            _leases++;
            if (_disposed)
                return new ConnectionLease<TConnection>(this, rented);

            var reused = Math.Min(Math.Max(count, 0), _idle.Count);
            rented.AddRange(_idle.GetRange(0, reused));
            _idle.RemoveRange(0, reused);
            _idleTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }

        while (rented.Count < count)
        {
            try
            {
                rented.Add(await _open(Interlocked.Increment(ref _opened)));
            }
            catch
            {
                break;
            }
        }

        return new ConnectionLease<TConnection>(this, rented);
    }

    internal void Return(IReadOnlyList<TConnection> connections, IReadOnlySet<TConnection> broken)
    {
        var toClose = new List<TConnection>();
        lock (_gate)
        {
            _leases--;

            foreach (var connection in connections)
            {
                if (_disposed || broken.Contains(connection) || _idle.Count >= _capacity)
                    toClose.Add(connection);
                else
                    _idle.Add(connection);
            }

            if (!_disposed && _leases == 0 && _idle.Count > 0)
                _idleTimer.Change(_idleTimeout, Timeout.InfiniteTimeSpan);
        }

        Close(toClose);
    }

    private void CloseIdle()
    {
        List<TConnection> toClose;
        lock (_gate)
        {
            if (_disposed || _leases > 0)
                return;
            toClose = _idle.ToList();
            _idle.Clear();
        }

        Close(toClose);
    }

    private static void Close(IEnumerable<TConnection> connections)
    {
        foreach (var connection in connections)
        {
            try
            {
                connection.Dispose();
            }
            catch (Exception ex)
            {
                Log.Error($"[Connections] Failed to close a connection: {ex.Message}");
            }
        }
    }

    /// <summary>Closes the idle connections now and every leased one as soon as its lease ends.</summary>
    public void Dispose()
    {
        List<TConnection> toClose;
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            toClose = _idle.ToList();
            _idle.Clear();
        }

        _idleTimer.Dispose();
        Close(toClose);
    }
}
