using Cinegram.Jellyfin;

namespace Cinegram.Titles;

/// <summary>
/// The Jellyfin movie list with provider ids, kept for <see cref="CacheFor"/> so finding a movie by
/// its TMDB id asks Jellyfin at most once per period, like <see cref="JellyfinSeriesDirectory"/>
/// does for series. A failed or slow request yields an empty list, which is cached for
/// <see cref="RetryAfter"/>. Concurrent readers share one request.
/// </summary>
public sealed class JellyfinMovieDirectory(JellyfinTitleClient? client, Func<DateTimeOffset>? now = null) : IDisposable
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<JellyfinItem> _movies = [];
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<JellyfinItem>> GetAsync(CancellationToken ct = default)
    {
        if (client is null) return [];
        if (_now() < _expiresAt) return _movies;

        await _gate.WaitAsync(ct);
        try
        {
            if (_now() < _expiresAt) return _movies;

            using var timeout = new CancellationTokenSource(RequestTimeout);
            try
            {
                _movies = await client.GetMoviesAsync(timeout.Token);
                _expiresAt = _now() + CacheFor;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                _movies = [];
                _expiresAt = _now() + RetryAfter;
            }

            return _movies;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
