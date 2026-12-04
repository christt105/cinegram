using Cinegram.MediaFiles;
using Xunit;
using Cinegram.Data;
using Cinegram.Jellyfin;

namespace Cinegram.Tests.Jellyfin;

public class PathTranslatorTests
{
    private static readonly PathMapping[] Mappings =
    [
        new("/media/disco/Peliculas", "/data/import/movies"),
        new("/media/disco/Series", "/data/import/shows")
    ];

    [Fact]
    public void Translate_RewritesTheMatchingPrefix()
    {
        Assert.Equal(
            "/data/import/movies/Enola Holmes 3 (2026)/Enola Holmes 3 (2026).mkv",
            PathTranslator.Translate("/media/disco/Peliculas/Enola Holmes 3 (2026)/Enola Holmes 3 (2026).mkv", Mappings));
    }

    [Fact]
    public void Translate_PicksTheMappingThatMatches()
    {
        Assert.Equal(
            "/data/import/shows/Pokémon/Season 01",
            PathTranslator.Translate("/media/disco/Series/Pokémon/Season 01", Mappings));
    }

    [Fact]
    public void Translate_MapsThePrefixItself()
    {
        Assert.Equal("/data/import/movies", PathTranslator.Translate("/media/disco/Peliculas", Mappings));
    }

    [Fact]
    public void Translate_OnlyRewritesTheLeadingPrefix()
    {
        Assert.Equal(
            "/data/import/movies/backup/media/disco/Peliculas/Movie.mkv",
            PathTranslator.Translate("/media/disco/Peliculas/backup/media/disco/Peliculas/Movie.mkv", Mappings));
    }

    [Fact]
    public void Translate_LeavesUnmatchedPathsAlone()
    {
        Assert.Equal("/elsewhere/Movie.mkv", PathTranslator.Translate("/elsewhere/Movie.mkv", Mappings));
    }

    [Fact]
    public void Translate_DoesNotMatchASiblingFolderSharingThePrefix()
    {
        PathMapping[] mappings = [new("/media/Movies", "/data/movies")];

        Assert.False(PathTranslator.TryTranslate("/media/Movies 4K/X.mkv", mappings, out var localPath));
        Assert.Equal("/media/Movies 4K/X.mkv", localPath);
    }

    [Fact]
    public void Translate_MapsEachSiblingFolderWithItsOwnMapping()
    {
        PathMapping[] mappings = [new("/media/Movies", "/data/movies"), new("/media/Movies 4K", "/data/movies4k")];

        Assert.Equal("/data/movies4k/X.mkv", PathTranslator.Translate("/media/Movies 4K/X.mkv", mappings));
        Assert.Equal("/data/movies/X.mkv", PathTranslator.Translate("/media/Movies/X.mkv", mappings));
    }

    [Fact]
    public void Translate_LongestPrefixWinsWhateverTheOrder()
    {
        PathMapping[] mappings = [new("/media", "/data/all"), new("/media/Movies", "/data/movies")];

        Assert.Equal("/data/movies/X.mkv", PathTranslator.Translate("/media/Movies/X.mkv", mappings));
        Assert.Equal("/data/all/Other/X.mkv", PathTranslator.Translate("/media/Other/X.mkv", mappings));
    }

    [Theory]
    [InlineData("/media/Movies/")]
    [InlineData("/media/Movies//")]
    public void Translate_MapsTheExactPrefixWithTrailingSlashes(string reported)
    {
        PathMapping[] mappings = [new("/media/Movies", "/data/movies")];

        Assert.Equal("/data/movies", PathTranslator.Translate(reported, mappings));
    }

    [Fact]
    public void Translate_MatchesCaseInsensitivelyOnTheBoundary()
    {
        PathMapping[] mappings = [new("/media/Movies", "/data/movies")];

        Assert.Equal("/data/movies/X.mkv", PathTranslator.Translate("/MEDIA/movies/X.mkv", mappings));
        Assert.Equal("/MEDIA/movies4k/X.mkv", PathTranslator.Translate("/MEDIA/movies4k/X.mkv", mappings));
    }

    [Fact]
    public void Translate_RootMappingMatchesEveryAbsolutePath()
    {
        var mappings = PathTranslator.ParseMap("/:/data/root").ToArray();

        Assert.Equal("/data/root/media/X.mkv", PathTranslator.Translate("/media/X.mkv", mappings));
        Assert.Equal("/data/root", PathTranslator.Translate("/", mappings));
    }

    [Fact]
    public void Translate_RootMappingLosesToALongerPrefix()
    {
        var mappings = PathTranslator.ParseMap("/:/data/root,/media/Movies:/data/movies").ToArray();

        Assert.Equal("/data/movies/X.mkv", PathTranslator.Translate("/media/Movies/X.mkv", mappings));
    }

    [Fact]
    public void ParseMap_ReadsCommaSeparatedPairs()
    {
        var parsed = PathTranslator.ParseMap(
            "/media/disco/Peliculas:/data/import/movies, /media/disco/Series:/data/import/shows").ToArray();

        Assert.Equal(Mappings, parsed);
    }

    [Fact]
    public void ParseMap_TrimsTrailingSlashes()
    {
        var parsed = PathTranslator.ParseMap("/media/movies/:/data/import/movies/").Single();

        Assert.Equal(new PathMapping("/media/movies", "/data/import/movies"), parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/media/movies")]
    [InlineData("/media/movies:")]
    [InlineData(":/data/import/movies")]
    public void ParseMap_SkipsWhatItCannotRead(string? map)
    {
        Assert.Empty(PathTranslator.ParseMap(map));
    }

    [Fact]
    public void TryTranslate_ReportsThatAMappingMatched()
    {
        Assert.True(PathTranslator.TryTranslate("/media/disco/Peliculas/Movie.mkv", Mappings, out var localPath));
        Assert.Equal("/data/import/movies/Movie.mkv", localPath);
    }

    [Fact]
    public void TryTranslate_ReportsThatNoMappingMatched()
    {
        Assert.False(PathTranslator.TryTranslate("/elsewhere/Movie.mkv", Mappings, out var localPath));
        Assert.Equal("/elsewhere/Movie.mkv", localPath);
    }

    [Fact]
    public void ConfiguredMappings_TakesTheImplicitTargetsFromTheLibraryDirectories()
    {
        var mappings = Configured(new()
        {
            ["JELLYFIN_PATH_MAP"] = null,
            ["MEDIA_ROOT"] = "/host/media",
            ["MOVIES_SUBDIR"] = null,
            ["SHOWS_SUBDIR"] = null,
            ["JELLYFIN_MOVIES_DIR"] = "/data/media/peliculas",
            ["JELLYFIN_SHOWS_DIR"] = "/data/media/series"
        });

        Assert.Equal(
            [
                new PathMapping("/host/media/movies", "/data/media/peliculas"),
                new PathMapping("/host/media/shows", "/data/media/series")
            ],
            mappings.ToArray());
    }

    [Fact]
    public void ConfiguredMappings_HonoursTheSubdirectoryOverrides()
    {
        var mappings = Configured(new()
        {
            ["JELLYFIN_PATH_MAP"] = null,
            ["MEDIA_ROOT"] = "/host/media/",
            ["MOVIES_SUBDIR"] = "Peliculas",
            ["SHOWS_SUBDIR"] = "Series",
            ["JELLYFIN_MOVIES_DIR"] = "/data/media/Peliculas",
            ["JELLYFIN_SHOWS_DIR"] = "/data/media/Series"
        });

        Assert.Equal(
            [
                new PathMapping("/host/media/Peliculas", "/data/media/Peliculas"),
                new PathMapping("/host/media/Series", "/data/media/Series")
            ],
            mappings.ToArray());
    }

    [Fact]
    public void ConfiguredMappings_PutsTheExplicitMapFirst()
    {
        var mappings = Configured(new()
        {
            ["JELLYFIN_PATH_MAP"] = "/media/disco/Peliculas:/data/media/movies",
            ["MEDIA_ROOT"] = "/host/media",
            ["MOVIES_SUBDIR"] = null,
            ["SHOWS_SUBDIR"] = null,
            ["JELLYFIN_MOVIES_DIR"] = "/data/media/movies",
            ["JELLYFIN_SHOWS_DIR"] = "/data/media/shows"
        });

        Assert.Equal(
            new PathMapping("/media/disco/Peliculas", "/data/media/movies"),
            mappings.First());
    }

    [Fact]
    public void ConfiguredMappings_AreEmptyWithoutAMediaRoot()
    {
        var mappings = Configured(new()
        {
            ["JELLYFIN_PATH_MAP"] = null,
            ["MEDIA_ROOT"] = null
        });

        Assert.Empty(mappings);
    }

    private static IReadOnlyList<PathMapping> Configured(Dictionary<string, string?> values)
    {
        Func<string, string?> read = name => values.GetValueOrDefault(name);
        return JellyfinSettings.Read(read, LibraryPaths.Read(read)).PathMappings;
    }
}
