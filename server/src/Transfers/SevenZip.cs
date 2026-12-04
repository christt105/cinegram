using System.Diagnostics;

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
        RunAsync("7z", $"x \"{archivePath}\" -o\"{outputDir}\" -y -bsp1", "extraction", ct, onPercent);

    public static Task SplitAsync(string filePath, string archivePath, long splitLimitBytes, CancellationToken ct) =>
        RunAsync("7z", $"a -mx0 -v{splitLimitBytes / 1_000_000}m \"{archivePath}\" \"{filePath}\"", "splitting", ct);

    /// <summary>Throws with the tool's own error output when it exits with a non-zero code.</summary>
    public static async Task RunAsync(string fileName, string arguments, string what, CancellationToken ct, Action<int>? onPercent = null)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(startInfo) ?? throw new Exception($"Failed to start {fileName}.");
        var output = ReadOutputAsync(process.StandardOutput, onPercent);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        await output;
        if (process.ExitCode != 0)
            throw new Exception($"{fileName} {what} failed with exit code {process.ExitCode}: {await error}");
    }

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
