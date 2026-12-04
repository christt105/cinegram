namespace Cinegram.Jellyfin;

/// <summary>
/// The Jellyfin series list, kept for <see cref="CacheFor"/> so listing transfers asks Jellyfin at
/// most once per period instead of once per task. A failed or slow request yields an empty list,
/// which is cached for <see cref="RetryAfter"/>. Concurrent readers share one request.
/// </summary>
public sealed class JellyfinSeriesDirectory(IJellyfinClient? client, Func<DateTimeOffset>? now = null) : IDisposable
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<JellyfinItem> _series = [];
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<JellyfinItem>> GetAsync(CancellationToken ct = default)
    {
        if (client is null) return [];
        if (_now() < _expiresAt) return _series;

        await _gate.WaitAsync(ct);
        try
        {
            if (_now() < _expiresAt) return _series;

            using var timeout = new CancellationTokenSource(RequestTimeout);
            try
            {
                _series = await client.GetSeriesAsync(timeout.Token);
                _expiresAt = _now() + CacheFor;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                _series = [];
                _expiresAt = _now() + RetryAfter;
            }

            return _series;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The series whose page shows <paramref name="jellyfinId"/>: itself when it is a series, else the
    /// series with TMDB id <paramref name="tmdbId"/>. Null when neither is known.
    /// </summary>
    public static JellyfinItem? SeriesFor(IReadOnlyList<JellyfinItem> series, string jellyfinId, int? tmdbId)
    {
        if (series.FirstOrDefault(s => s.Id == jellyfinId) is { } itself) return itself;
        if (tmdbId is null) return null;
        var tmdb = tmdbId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var matches = series.Where(s => s.TmdbId == tmdb).Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    public void Dispose() => _gate.Dispose();
}
