using Xunit;
using Cinegram.Titles;

namespace Cinegram.Tests.Titles;

public class TitleCacheTests
{
    private DateTimeOffset _now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Adding_past_the_capacity_drops_the_oldest_entry()
    {
        var cache = new TitleCache<int, int>(TimeSpan.FromHours(1), 2, () => _now);
        var fetches = 0;

        foreach (var key in new[] { 1, 2, 3 })
        {
            await cache.GetAsync(key, () => Task.FromResult(++fetches));
            _now += TimeSpan.FromSeconds(1);
        }
        await cache.GetAsync(3, () => Task.FromResult(++fetches));
        await cache.GetAsync(1, () => Task.FromResult(++fetches));

        Assert.Equal(2, cache.Count);
        Assert.Equal(4, fetches);
    }

    [Fact]
    public async Task Expired_entries_go_before_live_ones()
    {
        var cache = new TitleCache<int, int>(TimeSpan.FromMinutes(1), 2, () => _now);
        await cache.GetAsync(1, () => Task.FromResult(1));
        _now += TimeSpan.FromSeconds(50);
        await cache.GetAsync(2, () => Task.FromResult(2));
        _now += TimeSpan.FromSeconds(20);

        await cache.GetAsync(3, () => Task.FromResult(3));

        Assert.Equal(2, await cache.GetAsync(2, () => Task.FromResult(-1)));
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public async Task A_failed_fetch_is_not_kept()
    {
        var cache = new TitleCache<int, string>(TimeSpan.FromHours(1), 10, () => _now);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            cache.GetAsync(1, () => Task.FromException<string>(new HttpRequestException("down"))));
        await Task.Delay(50);

        Assert.Equal("ok", await cache.GetAsync(1, () => Task.FromResult("ok")));
    }
}
