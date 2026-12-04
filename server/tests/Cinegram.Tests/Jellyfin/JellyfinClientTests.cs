using System.Net;
using System.Net.Http;
using Xunit;
using Cinegram.Data;
using Cinegram.Jellyfin;

namespace Cinegram.Tests.Jellyfin;

public class JellyfinClientTests
{
    private sealed class CannedHandler : HttpMessageHandler
    {
        private readonly string _body;

        public CannedHandler(string body) => _body = body;

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_body, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private const string VirtualFolders = """
        [
          { "Name": "Peliculas", "CollectionType": "movies", "Locations": ["/media/disco/Peliculas"] },
          { "Name": "Series", "CollectionType": "tvshows", "Locations": ["/media/disco/Series", "/media/disco/Anime"] },
          { "Name": "Musica", "CollectionType": "music", "Locations": ["/media/disco/Musica"] },
          { "Name": "Vacia", "CollectionType": "movies", "Locations": [] }
        ]
        """;

    [Fact]
    public async Task GetLibraryLocationsAsync_ReadsOneEntryPerFolderOfEveryMovieAndShowLibrary()
    {
        var handler = new CannedHandler(VirtualFolders);
        using var client = new JellyfinClient("http://jellyfin:8096/", "token", handler: handler);

        var locations = await client.GetLibraryLocationsAsync();

        Assert.Equal(
            [
                new LibraryLocation("Peliculas", LibraryKind.Movies, "/media/disco/Peliculas"),
                new LibraryLocation("Series", LibraryKind.Shows, "/media/disco/Series"),
                new LibraryLocation("Series", LibraryKind.Shows, "/media/disco/Anime")
            ],
            locations);
    }

    [Fact]
    public async Task GetLibraryLocationsAsync_AuthenticatesAgainstTheVirtualFoldersEndpoint()
    {
        var handler = new CannedHandler("[]");
        using var client = new JellyfinClient("http://jellyfin:8096", "s3cret", handler: handler);

        await client.GetLibraryLocationsAsync();

        Assert.Equal("http://jellyfin:8096/Library/VirtualFolders", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("MediaBrowser", handler.LastRequest.Headers.Authorization?.Scheme);
        Assert.Equal("Token=\"s3cret\"", handler.LastRequest.Headers.Authorization?.Parameter);
        Assert.False(handler.LastRequest.Headers.Contains("X-Emby-Token"));
    }

    [Fact]
    public async Task GetEpisodesAsync_ReadsSeriesNumbersAndVirtualFlagAndSkipsItemsWithoutASeries()
    {
        var handler = new CannedHandler("""
            { "Items": [
              { "Id": "e1", "SeriesId": "s1", "ParentIndexNumber": 0, "IndexNumber": 7, "LocationType": "FileSystem" },
              { "Id": "e2", "SeriesId": "s1", "ParentIndexNumber": 1, "IndexNumber": 2, "LocationType": "Virtual" },
              { "Id": "e3", "SeriesId": "s2" },
              { "Id": "e4" }
            ] }
            """);
        using var client = new JellyfinClient("http://jellyfin:8096", "token", handler: handler);

        var episodes = await client.GetEpisodesAsync();

        Assert.Equal(
            [
                new JellyfinEpisode("s1", 0, 7, false),
                new JellyfinEpisode("s1", 1, 2, true),
                new JellyfinEpisode("s2", null, null, false)
            ],
            episodes);
        Assert.StartsWith("http://jellyfin:8096/Items?recursive=true&includeItemTypes=Episode",
            handler.LastRequest!.RequestUri!.ToString());
    }
}
