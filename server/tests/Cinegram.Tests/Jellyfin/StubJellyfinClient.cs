using System.Text.Json;
using Cinegram.Jellyfin;

namespace Cinegram.Tests.Jellyfin;

/// <summary>A Jellyfin client that answers the series list from memory and counts the requests.</summary>
public sealed class StubJellyfinClient(Func<IReadOnlyList<JellyfinItem>> series) : IJellyfinClient
{
    public int SeriesRequests { get; private set; }

    public Task<IReadOnlyList<JellyfinItem>> GetSeriesAsync(CancellationToken cancellationToken = default)
    {
        SeriesRequests++;
        return Task.FromResult(series());
    }

    public Task<IReadOnlyList<JellyfinEpisode>> GetEpisodesAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<JsonElement?> SearchSeriesByTmdbIdAsync(int tmdbId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task ApplyRemoteSearchAsync(string itemId, JsonElement result, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
