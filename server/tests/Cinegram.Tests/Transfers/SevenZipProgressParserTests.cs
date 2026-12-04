using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class SevenZipProgressParserTests
{
    [Fact]
    public void Feed_ReadsAPercentageOnceItsBackspacesArrive()
    {
        var parser = new SevenZipProgressParser();

        Assert.Equal(45, parser.Feed("  45%\b\b\b\b    \b\b\b\b"));
    }

    [Fact]
    public void Feed_ReadsPercentageWithFileCountAndName()
    {
        var parser = new SevenZipProgressParser();

        Assert.Equal(7, parser.Feed(" 7% 1 - Movie.mkv\b\b\b\b\b\b\b\b\b\b\b\b\b\b\b\b"));
    }

    [Fact]
    public void Feed_KeepsATokenSplitAcrossChunks()
    {
        var parser = new SevenZipProgressParser();

        Assert.Null(parser.Feed(" 1"));
        Assert.Null(parser.Feed("2%"));
        Assert.Equal(12, parser.Feed("\b\b"));
    }

    [Fact]
    public void Feed_ReturnsTheLastPercentageOfAChunk()
    {
        var parser = new SevenZipProgressParser();

        Assert.Equal(30, parser.Feed(" 10%\b\b\b\b 20%\b\b\b\b 30%\r"));
    }

    [Fact]
    public void Feed_IgnoresLinesWithoutAPercentage()
    {
        var parser = new SevenZipProgressParser();

        Assert.Null(parser.Feed("Extracting archive: t.7z.001\nPath = t.7z\nSize = 100%\n"));
    }

    [Fact]
    public void Feed_CapsAtOneHundred()
    {
        var parser = new SevenZipProgressParser();

        Assert.Equal(100, parser.Feed("999%\n"));
    }
}
