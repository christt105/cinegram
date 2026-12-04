using System.Net;
using Xunit;
using Cinegram.Tests.Titles;
using Cinegram.Tmdb;

namespace Cinegram.Tests.Tmdb;

public class TmdbApiTests
{
    private const string BreakingBad = """{"id": 1396, "name": "Breaking Bad", "first_air_date": "2008-01-20"}""";
    private const string MovieWithTheSameId = """{"id": 1396, "title": "Another title", "release_date": "1990-01-01"}""";

    private static TmdbApi Api(RecordingHandler handler) => new("key", "es-ES", handler, retryDelay: TimeSpan.Zero);

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private static RecordingHandler Answer(Func<string, HttpResponseMessage> byPath) =>
        new(request => Task.FromResult(byPath(request.RequestUri!.AbsolutePath)));

    [Fact]
    public async Task The_same_id_is_a_movie_or_a_series_depending_on_the_kind_asked()
    {
        var api = Api(Answer(path => RecordingHandler.Json(path.EndsWith("/tv/1396") ? BreakingBad : MovieWithTheSameId)));

        Assert.Equal(("tv", "Breaking Bad"), ((await api.GetAsync("tv", 1396))!.MediaType, (await api.GetAsync("tv", 1396))!.Name));
        Assert.Equal(("movie", "Another title"), ((await api.GetAsync("movie", 1396))!.MediaType, (await api.GetAsync("movie", 1396))!.Title));
    }

    [Fact]
    public async Task Only_a_404_means_not_found()
    {
        var api = Api(Answer(_ => Status(HttpStatusCode.NotFound)));

        Assert.Null(await api.GetAsync("movie", 1396));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Other_errors_throw(HttpStatusCode status)
    {
        var handler = Answer(_ => Status(status));

        var ex = await Assert.ThrowsAsync<TmdbUnavailableException>(() => Api(handler).GetAsync("movie", 1396));

        Assert.Equal(status, ex.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_network_failure_throws()
    {
        var api = Api(new RecordingHandler(_ => throw new HttpRequestException("connection refused")));

        await Assert.ThrowsAsync<TmdbUnavailableException>(() => api.GetAsync("tv", 1396));
    }

    [Fact]
    public async Task Invalid_json_throws()
    {
        var api = Api(Answer(_ => RecordingHandler.Json("<html>")));

        await Assert.ThrowsAsync<TmdbUnavailableException>(() => api.GetAsync("tv", 1396));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_503_or_429_is_retried_once(HttpStatusCode status)
    {
        var calls = 0;
        var handler = Answer(_ => ++calls == 1 ? Status(status) : RecordingHandler.Json(BreakingBad));

        var title = await Api(handler).GetAsync("tv", 1396);

        Assert.Equal("Breaking Bad", title!.Name);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task A_second_503_throws()
    {
        var handler = Answer(_ => Status(HttpStatusCode.ServiceUnavailable));

        await Assert.ThrowsAsync<TmdbUnavailableException>(() => Api(handler).GetAsync("tv", 1396));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Searches_throw_on_errors_too()
    {
        var api = Api(Answer(_ => Status(HttpStatusCode.InternalServerError)));

        await Assert.ThrowsAsync<TmdbUnavailableException>(() => api.SearchAsync("movie", "Dune", 2021));
    }

    [Fact]
    public async Task A_503_never_falls_through_to_the_other_kind()
    {
        var handler = Answer(path => path.EndsWith("/movie/1396")
            ? Status(HttpStatusCode.ServiceUnavailable)
            : RecordingHandler.Json(BreakingBad));
        var identifier = new TmdbIdentifier(Api(handler));

        await Assert.ThrowsAsync<TmdbUnavailableException>(() => identifier.IdentifyByTmdbIdAsync(1396, "movie"));
        Assert.Equal(0, handler.Count("/tv/"));
    }

    [Fact]
    public async Task A_missing_id_falls_through_to_the_other_kind()
    {
        var handler = Answer(path => path.EndsWith("/movie/1396") ? Status(HttpStatusCode.NotFound) : RecordingHandler.Json(BreakingBad));
        var identifier = new TmdbIdentifier(Api(handler));

        var title = await identifier.IdentifyByTmdbIdAsync(1396, "movie");

        Assert.Equal(("tv", 1396), (title!.MediaType, title.Id));
    }

    [Fact]
    public async Task The_tv_hint_finds_the_series_before_a_movie_with_the_same_id()
    {
        var handler = Answer(path => RecordingHandler.Json(path.EndsWith("/tv/1396") ? BreakingBad : MovieWithTheSameId));

        var title = await new TmdbIdentifier(Api(handler)).IdentifyByTmdbIdAsync(1396, "tv");

        Assert.Equal("Breaking Bad", title!.Name);
        Assert.Equal(0, handler.Count("/movie/"));
    }

    [Theory]
    [InlineData("movie", "movie")]
    [InlineData("tv", "tv")]
    [InlineData("series", "tv")]
    [InlineData("Series", "tv")]
    [InlineData("person", null)]
    [InlineData(null, null)]
    public void Media_types_normalize_to_tmdb_names(string? raw, string? expected) =>
        Assert.Equal(expected, TmdbMediaType.Normalize(raw));
}
