using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>
/// Runs 7z for the transfers: extracting a downloaded archive and cutting a large upload into
/// store-only volumes. Cancelling kills the process, so a cancelled transfer does not keep
/// extracting or packing gigabytes in the background.
/// </summary>
public static class SevenZip
{
    /// <summary>Extracts an archive, reporting the percentage 7z prints while it works.</summary>
    public static Task ExtractAsync(string archivePath, string outputDir, CancellationToken ct, Action<int>? onPercent = null) =>
        ExternalTool.RunAsync("7z", ["x", $"-o{outputDir}", "-y", "-bsp1", "--", archivePath], "extraction", ct,
            readOutput: reader => ReadOutputAsync(reader, onPercent));

    public static Task SplitAsync(string filePath, string archivePath, long splitLimitBytes, CancellationToken ct) =>
        ExternalTool.RunAsync("7z", ["a", "-mx0", $"-v{splitLimitBytes / 1_000_000}m", "--", archivePath, filePath], "splitting", ct);

    private static async Task ReadOutputAsync(StreamReader reader, Action<int>? onPercent)
    {
        if (onPercent is null)
        {
            await reader.ReadToEndAsync(CancellationToken.None);
            return;
        }

        var parser = new SevenZipProgressParser();
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer, CancellationToken.None)) > 0)
        {
            if (parser.Feed(buffer.AsSpan(0, read)) is { } percent) onPercent(percent);
        }
    }
}
