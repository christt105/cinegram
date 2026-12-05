using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class ConnectionPoolTests
{
    private static readonly TimeSpan LongIdle = TimeSpan.FromHours(1);

    private sealed class FakeConnection : IDisposable
    {
        public FakeConnection(int number) => Number = number;

        public int Number { get; }

        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    /// <summary>Opens numbered fake connections and remembers every one, optionally failing some opens.</summary>
    private sealed class Opener
    {
        private readonly List<FakeConnection> _opened = new();

        public Func<int, bool> Fails { get; set; } = _ => false;

        public IReadOnlyList<FakeConnection> Opened
        {
            get { lock (_opened) return _opened.ToList(); }
        }

        public async Task<FakeConnection> OpenAsync(int number)
        {
            await Task.Yield();
            if (Fails(number))
                throw new InvalidOperationException($"connection {number} refused");

            var connection = new FakeConnection(number);
            lock (_opened) _opened.Add(connection);
            return connection;
        }
    }

    [Fact]
    public async Task RentAsync_ReusesTheSameConnectionsForEveryFile()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, LongIdle);

        var seen = new List<FakeConnection>();
        for (var file = 0; file < 12; file++)
        {
            using var lease = await pool.RentAsync(2);
            Assert.Equal(2, lease.Connections.Count);
            seen.AddRange(lease.Connections);
        }

        Assert.Equal(2, opener.Opened.Count);
        Assert.Equal(2, seen.Distinct().Count());
        Assert.All(opener.Opened, c => Assert.False(c.Disposed));
        Assert.Equal(2, pool.IdleCount);
    }

    [Fact]
    public async Task RentAsync_ReplacesABrokenConnectionOnlyWhenOneIsNeededAgain()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, LongIdle);

        FakeConnection broken;
        FakeConnection healthy;
        using (var lease = await pool.RentAsync(2))
        {
            broken = lease.Connections[0];
            healthy = lease.Connections[1];
            lease.MarkBroken(broken);
            Assert.False(broken.Disposed);
        }

        Assert.True(broken.Disposed);
        Assert.Equal(1, pool.IdleCount);
        Assert.Equal(2, opener.Opened.Count);

        using (var lease = await pool.RentAsync(2))
        {
            Assert.Contains(healthy, lease.Connections);
            Assert.DoesNotContain(broken, lease.Connections);
            Assert.Equal(2, lease.Connections.Count);
        }

        Assert.Equal(3, opener.Opened.Count);
    }

    [Fact]
    public async Task RentAsync_GoesOnWithFewerConnectionsWhenOneCannotBeOpened()
    {
        var opener = new Opener { Fails = number => number == 2 };
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 3, LongIdle);

        using (var lease = await pool.RentAsync(3))
            Assert.Single(lease.Connections);

        opener.Fails = _ => false;
        using (var lease = await pool.RentAsync(3))
            Assert.Equal(3, lease.Connections.Count);

        Assert.Equal(3, opener.Opened.Count);
    }

    [Fact]
    public async Task RentAsync_OpensOwnConnectionsWhenTheIdleOnesAreTaken()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, LongIdle);

        var first = await pool.RentAsync(2);
        var second = await pool.RentAsync(2);

        Assert.Empty(first.Connections.Intersect(second.Connections));
        first.Dispose();
        second.Dispose();

        Assert.Equal(4, opener.Opened.Count);
        Assert.Equal(2, pool.IdleCount);
        Assert.Equal(2, opener.Opened.Count(c => c.Disposed));
    }

    [Fact]
    public async Task RentAsync_HandsOutNothingWhenAskedForNothing()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, LongIdle);

        using var lease = await pool.RentAsync(0);

        Assert.Empty(lease.Connections);
        Assert.Empty(opener.Opened);
    }

    [Fact]
    public async Task Lease_ReturnsItsConnectionsOnlyOnce()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 1, LongIdle);

        var lease = await pool.RentAsync(1);
        lease.Dispose();
        lease.Dispose();

        Assert.Equal(1, pool.IdleCount);
    }

    [Fact]
    public async Task IdleConnectionsAreClosedAfterTheIdleTimeout()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, TimeSpan.FromMilliseconds(50));

        using (await pool.RentAsync(2))
        {
        }

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (pool.IdleCount > 0 && DateTime.UtcNow < deadline)
            await Task.Delay(20);

        Assert.Equal(0, pool.IdleCount);
        Assert.All(opener.Opened, c => Assert.True(c.Disposed));
    }

    [Fact]
    public async Task IdleTimeoutLeavesLeasedConnectionsAlone()
    {
        var opener = new Opener();
        using var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, TimeSpan.FromMilliseconds(30));

        using (await pool.RentAsync(1))
        {
        }

        using var lease = await pool.RentAsync(1);
        await Task.Delay(200);

        Assert.False(lease.Connections[0].Disposed);
    }

    [Fact]
    public async Task Dispose_ClosesIdleConnectionsAtOnceAndLeasedOnesOnReturn()
    {
        var opener = new Opener();
        var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, LongIdle);
        using (await pool.RentAsync(2))
        {
        }
        var lease = await pool.RentAsync(1);
        var idle = opener.Opened.Except(lease.Connections).ToList();

        pool.Dispose();

        Assert.Single(idle);
        Assert.All(idle, c => Assert.True(c.Disposed));
        Assert.All(lease.Connections, c => Assert.False(c.Disposed));

        lease.Dispose();

        Assert.All(opener.Opened, c => Assert.True(c.Disposed));
        Assert.Equal(0, pool.IdleCount);
    }

    [Fact]
    public async Task RentAsync_OpensNothingOnceDisposed()
    {
        var opener = new Opener();
        var pool = new ConnectionPool<FakeConnection>(opener.OpenAsync, capacity: 2, LongIdle);
        pool.Dispose();

        using var lease = await pool.RentAsync(2);

        Assert.Empty(lease.Connections);
        Assert.Empty(opener.Opened);
    }

    [Fact]
    public void Constructor_RejectsInvalidSettings()
    {
        var opener = new Opener();
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectionPool<FakeConnection>(opener.OpenAsync, -1, LongIdle));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConnectionPool<FakeConnection>(opener.OpenAsync, 1, TimeSpan.Zero));
    }
}
