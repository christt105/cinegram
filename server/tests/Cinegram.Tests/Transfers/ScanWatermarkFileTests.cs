using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class ScanWatermarkFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("watermark-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Read_ReturnsNullWhenTheFileDoesNotExist()
    {
        Assert.Null(new ScanWatermarkFile(Path.Combine(_dir, "w")).Read());
    }

    [Fact]
    public void WriteThenRead_RoundTrips()
    {
        var file = new ScanWatermarkFile(Path.Combine(_dir, "nested", "w"));

        file.Write(28325);

        Assert.Equal(28325, file.Read());
    }

    [Fact]
    public void Read_ReturnsNullForUnparsableContent()
    {
        var path = Path.Combine(_dir, "w");
        File.WriteAllText(path, "abc");

        Assert.Null(new ScanWatermarkFile(path).Read());
    }
}
