namespace Cinegram.Transfers;

/// <summary>
/// The parts of one file still to be read, shared by the readers of a <see cref="RangedFileDownloader"/>.
/// </summary>
/// <remarks>
/// Each reader starts with the offsets of its own contiguous range. A reader that is dropped hands
/// whatever it had not finished to a shared pool, and the readers still standing take from that pool
/// once their own range runs dry, so losing one connection costs speed but never the parts already
/// written. A reader with nothing left to take waits instead of leaving, because a part that is still
/// in flight on a failing reader may come back to the pool at any moment.
/// </remarks>
internal sealed class RangedDownloadWork
{
    private readonly Queue<long>[] _own;
    private readonly bool[] _dropped;
    private readonly Queue<long> _orphans = new();
    private readonly object _gate = new();
    private TaskCompletionSource _changed = NewSignal();
    private long _remaining;
    private int _readersLeft;

    public RangedDownloadWork(IReadOnlyList<ByteRange> ranges, int readers, int partSize)
    {
        _own = new Queue<long>[readers];
        _dropped = new bool[readers];
        _readersLeft = readers;

        for (var i = 0; i < readers; i++)
        {
            _own[i] = new Queue<long>();
            if (i >= ranges.Count)
                continue;

            for (var offset = ranges[i].Offset; offset < ranges[i].End; offset += partSize)
                _own[i].Enqueue(offset);
            _remaining += _own[i].Count;
        }
    }

    /// <summary>
    /// The next offset for <paramref name="reader"/>, or null once the file is complete or the reader
    /// has been dropped.
    /// </summary>
    public async Task<long?> TakeAsync(int reader, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task changed;
            lock (_gate)
            {
                if (_dropped[reader] || _remaining == 0)
                    return null;
                if (_own[reader].TryDequeue(out var own))
                    return own;
                if (_orphans.TryDequeue(out var orphan))
                    return orphan;
                changed = _changed.Task;
            }

            await changed.WaitAsync(cancellationToken);
        }
    }

    /// <summary>Records that the part at an offset has been written.</summary>
    public void Complete()
    {
        lock (_gate)
        {
            if (--_remaining == 0)
                Signal();
        }
    }

    /// <summary>
    /// Puts back the part at <paramref name="offset"/> that <paramref name="reader"/> failed to read,
    /// and drops that reader, moving the rest of its range to the shared pool.
    /// </summary>
    /// <returns>True the first time the reader is dropped, so the caller reports it only once.</returns>
    public bool Abandon(int reader, long offset)
    {
        lock (_gate)
        {
            _orphans.Enqueue(offset);

            var firstTime = !_dropped[reader];
            if (firstTime)
            {
                _dropped[reader] = true;
                _readersLeft--;
                while (_own[reader].TryDequeue(out var left))
                    _orphans.Enqueue(left);
            }

            Signal();
            return firstTime;
        }
    }

    /// <summary>Whether every reader has been dropped, which leaves nobody to finish the file.</summary>
    public bool NoReadersLeft
    {
        get { lock (_gate) return _readersLeft == 0; }
    }

    private void Signal()
    {
        var previous = _changed;
        _changed = NewSignal();
        previous.TrySetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
