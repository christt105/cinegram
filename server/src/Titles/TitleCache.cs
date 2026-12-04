namespace Cinegram.Titles;

/// <summary>
/// An in-memory cache of fetched values that live for <c>ttl</c> and are never more than
/// <c>capacity</c>: adding past it drops the expired entries first and then the oldest. Concurrent
/// readers of the same key share one fetch. A fetch that fails is not kept, so the next reader
/// tries again.
/// </summary>
public sealed class TitleCache<TKey, TValue>(TimeSpan ttl, int capacity, Func<DateTimeOffset>? now = null)
    where TKey : notnull
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly Dictionary<TKey, (Task<TValue> Value, DateTimeOffset ExpiresAt)> _entries = new();

    public int Count
    {
        get
        {
            lock (_entries) return _entries.Count;
        }
    }

    public Task<TValue> GetAsync(TKey key, Func<Task<TValue>> fetch)
    {
        Task<TValue> task;
        lock (_entries)
        {
            if (_entries.TryGetValue(key, out var entry) && entry.ExpiresAt > _now())
                return entry.Value;

            _entries.Remove(key);
            MakeRoom();
            task = Task.Run(fetch);
            _entries[key] = (task, _now() + ttl);
        }

        task.ContinueWith(failed => Forget(key, failed),
            CancellationToken.None, TaskContinuationOptions.NotOnRanToCompletion, TaskScheduler.Default);
        return task;
    }

    private void MakeRoom()
    {
        if (_entries.Count < capacity) return;

        var at = _now();
        foreach (var expired in _entries.Where(e => e.Value.ExpiresAt <= at).Select(e => e.Key).ToList())
            _entries.Remove(expired);

        while (_entries.Count >= capacity)
            _entries.Remove(_entries.MinBy(e => e.Value.ExpiresAt).Key);
    }

    private void Forget(TKey key, Task<TValue> failed)
    {
        lock (_entries)
        {
            if (_entries.TryGetValue(key, out var entry) && entry.Value == failed)
                _entries.Remove(key);
        }
    }
}
