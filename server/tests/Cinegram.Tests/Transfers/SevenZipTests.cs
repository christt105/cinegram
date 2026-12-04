using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class SevenZipTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sevenzip-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task ExtractAsync_ReportsNonDecreasingPercentages()
    {
        var source = Path.Combine(_dir, "movie.bin");
        await File.WriteAllBytesAsync(source, new byte[8 * 1024 * 1024]);
        var archive = Path.Combine(_dir, "movie.7z");
        await SevenZip.SplitAsync(source, archive, 100_000_000, CancellationToken.None);
        var output = Path.Combine(_dir, "out");

        var percents = new List<int>();
        await SevenZip.ExtractAsync(Path.Combine(_dir, "movie.7z.001"), output, CancellationToken.None, percents.Add);

        Assert.True(File.Exists(Path.Combine(output, "movie.bin")));
        Assert.NotEmpty(percents);
        Assert.Equal(percents.Order(), percents);
    }

    [Fact]
    public async Task ExtractAsync_ThrowsWithTheToolsErrorOnABadArchive()
    {
        var bad = Path.Combine(_dir, "bad.7z");
        await File.WriteAllTextAsync(bad, "not an archive");

        var ex = await Assert.ThrowsAsync<Exception>(() =>
            SevenZip.ExtractAsync(bad, Path.Combine(_dir, "out"), CancellationToken.None, _ => { }));

        Assert.Contains("extraction failed", ex.Message);
    }
}
