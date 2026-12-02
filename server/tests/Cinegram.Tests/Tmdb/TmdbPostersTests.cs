using System.Text.Json;
using Xunit;
using Cinegram.Tmdb;

namespace Cinegram.Tests.Tmdb;

public class TmdbPostersTests
{
    [Fact]
    public void Posters_keep_their_language_and_the_title_its_original_language()
    {
        using var doc = JsonDocument.Parse("""
            {
              "original_language": "ja",
              "images": {
                "posters": [
                  { "file_path": "/es.jpg", "iso_639_1": "es" },
                  { "file_path": "/none.jpg", "iso_639_1": null },
                  { "file_path": "/xx.jpg", "iso_639_1": "xx" },
                  { "iso_639_1": "en" },
                  { "file_path": "/ja.jpg" }
                ]
              }
            }
            """);

        var posters = TmdbApi.ParsePosters(doc.RootElement);

        Assert.Equal("ja", posters.OriginalLanguage);
        Assert.Equal(
            [new TmdbPoster("/es.jpg", "es"), new("/none.jpg", null), new("/xx.jpg", null), new("/ja.jpg", null)],
            posters.Posters);
    }

    [Fact]
    public void Details_without_images_have_no_posters()
    {
        using var doc = JsonDocument.Parse("""{ "original_language": "en" }""");

        var posters = TmdbApi.ParsePosters(doc.RootElement);

        Assert.Equal("en", posters.OriginalLanguage);
        Assert.Empty(posters.Posters);
    }
}
