using Xunit;
using Cinegram.MediaFiles;

namespace Cinegram.Tests.MediaFiles;

public class MediaNamingTests
{
    [Theory]
    [InlineData("1080p", null, " - [1080p]")]
    [InlineData("1080p/HDR", null, " - [1080pHDR]")]
    [InlineData("1080p/../../x", null, " - [1080p.x]")]
    [InlineData("..", null, " - [.]")]
    [InlineData("1080p\\..\\x", "Latino/../..", " - [1080p.x Latino.]")]
    [InlineData("10\0" + "80p", "It's \"Remux\"", " - [1080p It's \"Remux\"]")]
    [InlineData("[1080p]", "[x]", " - [1080p x]")]
    public void Quality_and_suffix_cannot_add_or_leave_a_folder(string quality, string? suffix, string expected)
    {
        var tag = MediaNaming.BuildVersionTag(quality, suffix);

        Assert.Equal(expected, tag);
        Assert.DoesNotContain('/', tag);
        Assert.DoesNotContain('\\', tag);
        Assert.DoesNotContain('\0', tag);
        Assert.DoesNotContain("..", tag);
    }

    [Fact]
    public void An_empty_quality_and_suffix_add_nothing()
    {
        Assert.Equal("", MediaNaming.BuildVersionTag("  ", "/"));
    }
}
