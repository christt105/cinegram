using Xunit;
using Cinegram.Jellyfin;
using Cinegram.MediaFiles;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class UploadSourcePathTests
{
    private static readonly LibraryPaths Library = new("/data/media/movies", "/data/media/shows", "/data/media/downloads");

    private static readonly PathMapping[] Mappings =
    [
        new("/media/disco/Peliculas", "/data/media/movies"),
        new("/media/disco/Anime", "/data/media/anime"),
    ];

    [Theory]
    [InlineData("/media/disco/Peliculas/Origen (2010)/Origen (2010).mkv", "/data/media/movies/Origen (2010)/Origen (2010).mkv")]
    [InlineData("/media/disco/Anime/Show/Season 01", "/data/media/anime/Show/Season 01")]
    [InlineData("/data/media/shows/Show/Season 01/It's \"E01\".mkv", "/data/media/shows/Show/Season 01/It's \"E01\".mkv")]
    public void A_path_inside_a_mapped_library_is_accepted(string reported, string expected)
    {
        Assert.True(UploadSourcePath.TryResolve(reported, Mappings, Library, out var local));
        Assert.Equal(expected, local);
    }

    [Theory]
    [InlineData("/data/user_client.session")]
    [InlineData("/etc/passwd")]
    [InlineData("/media/disco/Peliculas/../../../data/user_client.session")]
    [InlineData("/media/disco/Peliculas/..")]
    [InlineData("/data/media/movies/../../bot.sqlite")]
    [InlineData("/media/disco/Peliculas")]
    [InlineData("/data/media/movies")]
    [InlineData("/data/media/movies/movie\0.mkv")]
    [InlineData("Peliculas/movie.mkv")]
    [InlineData("")]
    public void A_path_outside_every_mapped_library_is_refused(string reported)
    {
        Assert.False(UploadSourcePath.TryResolve(reported, Mappings, Library, out _));
    }
}
