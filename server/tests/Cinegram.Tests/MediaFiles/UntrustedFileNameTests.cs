using Xunit;
using Cinegram.MediaFiles;

namespace Cinegram.Tests.MediaFiles;

public class UntrustedFileNameTests
{
    [Theory]
    [InlineData("Movie (2020).mkv", "Movie (2020).mkv")]
    [InlineData("It's \"quoted\".mkv", "It's \"quoted\".mkv")]
    [InlineData("season/Pack.zip.001", "Pack.zip.001")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("/data/db/database.db", "database.db")]
    [InlineData("folder/", "folder")]
    [InlineData("..mkv", "..mkv")]
    public void Only_the_last_path_component_is_kept(string name, string expected)
    {
        Assert.Equal(expected, UntrustedFileName.Clean(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../")]
    [InlineData("a/..")]
    [InlineData("/")]
    [InlineData("movie\0.mkv")]
    public void Names_that_leave_nothing_usable_are_rejected(string? name)
    {
        Assert.Null(UntrustedFileName.Clean(name));
    }
}
