using System.Diagnostics;
using Xunit;
using Cinegram.Infrastructure;

namespace Cinegram.Tests.Infrastructure;

public class ExternalToolTests
{
    [Theory]
    [InlineData("It's \"quoted\".mkv")]
    [InlineData("two  spaces and a $HOME.mkv")]
    [InlineData("-starts-with-a-dash.mkv")]
    [InlineData("back\\slash; rm -rf x.mkv")]
    public async Task Each_argument_reaches_the_tool_exactly_as_given(string name)
    {
        var output = await ExternalTool.RunAsync("printf", ["%s", name], "test", CancellationToken.None);

        Assert.Equal(name, output);
    }

    [Fact]
    public async Task Cancelling_kills_the_tool()
    {
        using var cts = new CancellationTokenSource();
        var clock = Stopwatch.StartNew();
        var run = ExternalTool.RunAsync("sleep", ["30"], "test", cts.Token);

        await Task.Delay(200);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Took {clock.Elapsed}");
    }

    [Fact]
    public async Task A_tool_that_outlives_its_timeout_is_killed_with_its_children()
    {
        var marker = Path.Combine(Path.GetTempPath(), $"cinegram-external-tool-{Guid.NewGuid():N}");
        var clock = Stopwatch.StartNew();

        var error = await Assert.ThrowsAsync<TimeoutException>(() => ExternalTool.RunAsync(
            "sh", ["-c", $"(sleep 2; touch '{marker}') & wait"], "probe", CancellationToken.None, TimeSpan.FromMilliseconds(300)));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"Took {clock.Elapsed}");
        Assert.Contains("sh probe did not finish", error.Message);
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        Assert.False(File.Exists(marker), "The child process survived the kill.");
    }

    [Fact]
    public async Task A_failing_tool_reports_its_error_output()
    {
        var error = await Assert.ThrowsAsync<Exception>(() =>
            ExternalTool.RunAsync("sh", ["-c", "echo broken archive >&2; exit 2"], "extraction", CancellationToken.None));

        Assert.Equal("sh extraction failed with exit code 2: broken archive\n", error.Message);
    }

    [Fact]
    public async Task A_tool_that_cannot_start_says_so()
    {
        await Assert.ThrowsAnyAsync<Exception>(() =>
            ExternalTool.RunAsync("cinegram-no-such-tool", [], "test", CancellationToken.None));
    }
}
