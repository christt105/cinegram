using System.Diagnostics;

namespace Cinegram.Infrastructure;

/// <summary>
/// Runs the external tools (7z, ffprobe). Arguments go one by one through
/// <see cref="ProcessStartInfo.ArgumentList"/>, so a quote or a space in a file name stays part of
/// that argument. Cancelling or running past the timeout kills the whole process tree, so a hung
/// tool never holds the transfer queue.
/// </summary>
public static class ExternalTool
{
    /// <summary>
    /// Runs <paramref name="fileName"/> and returns what it wrote to standard output. Throws with
    /// the tool's own error output when it exits with a non-zero code, a <see cref="TimeoutException"/>
    /// when it outlives <paramref name="timeout"/> and an <see cref="OperationCanceledException"/>
    /// when <paramref name="ct"/> is cancelled.
    /// </summary>
    /// <param name="what">What the run does, for the error message ("extraction", "probe").</param>
    /// <param name="readOutput">Consumes standard output itself, e.g. to follow progress; the
    /// returned text is then empty.</param>
    public static async Task<string> RunAsync(
        string fileName, IEnumerable<string> arguments, string what, CancellationToken ct,
        TimeSpan? timeout = null, Func<StreamReader, Task>? readOutput = null)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo) ?? throw new Exception($"Failed to start {fileName}.");
        var output = readOutput is null
            ? process.StandardOutput.ReadToEndAsync(CancellationToken.None)
            : ReadWith(readOutput, process.StandardOutput);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeout is { } limit) deadline.CancelAfter(limit);

        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            await process.WaitForExitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"{fileName} {what} did not finish within {timeout}.");
        }

        var text = await output;
        if (process.ExitCode != 0)
            throw new Exception($"{fileName} {what} failed with exit code {process.ExitCode}: {await error}");
        return text;
    }

    private static async Task<string> ReadWith(Func<StreamReader, Task> readOutput, StreamReader reader)
    {
        await readOutput(reader);
        return "";
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
