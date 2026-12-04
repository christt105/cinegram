namespace Cinegram.Jellyfin;

/// <summary>
/// The last <see cref="JellyfinClient.CheckConnectionAsync"/> result, kept for
/// <see cref="CacheFor"/> so a web polling every few seconds asks Jellyfin at most twice a minute.
/// Concurrent readers share one request.
/// </summary>
public sealed class JellyfinStatusCheck : IDisposable
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private readonly JellyfinClient? _client;
    private readonly Func<DateTimeOffset> _now;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private JellyfinConnection? _last;
    private DateTimeOffset _checkedAt;

    public JellyfinStatusCheck(JellyfinSettings settings, Func<DateTimeOffset>? now = null,
        HttpMessageHandler? handler = null)
    {
        if (settings is { Url: { } url, Token: { } token })
            _client = new JellyfinClient(url, token, RequestTimeout, handler);
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public async Task<JellyfinConnection> GetAsync(CancellationToken ct = default)
    {
        if (_client is null) return JellyfinConnection.NotConfigured;
        if (Fresh() is { } cached) return cached;

        await _gate.WaitAsync(ct);
        try
        {
            if (Fresh() is { } checkedMeanwhile) return checkedMeanwhile;

            _last = await _client.CheckConnectionAsync(CancellationToken.None);
            _checkedAt = _now();
            return _last;
        }
        finally
        {
            _gate.Release();
        }
    }

    private JellyfinConnection? Fresh() => _last is not null && _now() - _checkedAt < CacheFor ? _last : null;

    public void Dispose()
    {
        _client?.Dispose();
        _gate.Dispose();
    }
}
