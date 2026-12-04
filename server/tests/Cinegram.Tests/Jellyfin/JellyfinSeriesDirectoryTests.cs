using Xunit;
using Cinegram.Jellyfin;

namespace Cinegram.Tests.Jellyfin;

public class JellyfinSeriesDirectoryTests
{
    private static JellyfinItem Series(string id, string? tmdb) =>
        new(id, id, $"/shows/{id}", tmdb is null ? new Dictionary<string, string>() : new() { ["Tmdb"] = tmdb });

    [Fact]
    public async Task Asks_Jellyfin_once_per_cache_period()
    {
        var now = DateTimeOffset.Parse("2026-12-04T10:00:00Z");
        var client = new StubJellyfinClient(() => [Series("s1", "1429")]);
        using var directory = new JellyfinSeriesDirectory(client, () => now);

        Assert.Equal("s1", Assert.Single(await directory.GetAsync()).Id);
        await directory.GetAsync();
        Assert.Equal(1, client.SeriesRequests);

        now += JellyfinSeriesDirectory.CacheFor;
        await directory.GetAsync();
        Assert.Equal(2, client.SeriesRequests);
    }

    [Fact]
    public async Task A_failed_request_yields_no_series_and_is_retried_later()
    {
        var now = DateTimeOffset.Parse("2026-12-04T10:00:00Z");
        var fail = true;
        var client = new StubJellyfinClient(() => fail ? throw new HttpRequestException("down") : [Series("s1", "1429")]);
        using var directory = new JellyfinSeriesDirectory(client, () => now);

        Assert.Empty(await directory.GetAsync());
        fail = false;
        Assert.Empty(await directory.GetAsync());

        now += JellyfinSeriesDirectory.RetryAfter;
        Assert.Single(await directory.GetAsync());
    }

    [Fact]
    public async Task Without_Jellyfin_there_are_no_series()
    {
        using var directory = new JellyfinSeriesDirectory(null);
        Assert.Empty(await directory.GetAsync());
    }

    [Fact]
    public void SeriesFor_prefers_the_item_itself_then_a_single_tmdb_match()
    {
        IReadOnlyList<JellyfinItem> series = [Series("s1", "1429"), Series("s2", "99"), Series("s3", "99")];

        Assert.Equal("s2", JellyfinSeriesDirectory.SeriesFor(series, "s2", 1429)?.Id);
        Assert.Equal("s1", JellyfinSeriesDirectory.SeriesFor(series, "episode-7", 1429)?.Id);
        Assert.Null(JellyfinSeriesDirectory.SeriesFor(series, "episode-7", 99));
        Assert.Null(JellyfinSeriesDirectory.SeriesFor(series, "episode-7", 5));
        Assert.Null(JellyfinSeriesDirectory.SeriesFor(series, "episode-7", null));
    }
}
