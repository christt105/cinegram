using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class DownloadLiveTrackerTests
{
    private long _now;
    private readonly DownloadLiveTracker _tracker;

    public DownloadLiveTrackerTests() => _tracker = new DownloadLiveTracker(() => _now);

    [Fact]
    public void Get_IsNullForATaskThatIsNotRunning() => Assert.Null(_tracker.Get(1));

    [Fact]
    public void Begin_StartsDownloadingAtThePartOne()
    {
        _tracker.Begin(1, 8, 16_000);

        var state = _tracker.Get(1)!;
        Assert.Equal(DownloadPhase.Downloading, state.Phase);
        Assert.Equal(1, state.Part);
        Assert.Equal(8, state.PartCount);
        Assert.Equal(16_000, state.BytesTotal);
        Assert.Null(state.ExtractPercent);
    }

    [Fact]
    public void ReportBytes_GivesSpeedAndEta()
    {
        _tracker.Begin(1, 2, 10_000);
        _now = 0;
        _tracker.ReportBytes(1, 0);
        _now = 2_000;
        _tracker.ReportBytes(1, 2_000);
        _tracker.SetPart(1, 2);

        var state = _tracker.Get(1)!;
        Assert.Equal(2, state.Part);
        Assert.Equal(2_000, state.BytesDone);
        Assert.Equal(1_000, state.BytesPerSecond);
        Assert.Equal(8, state.EtaSeconds);
    }

    [Fact]
    public void Phases_FollowDownloadingThenExtractingThenMoving()
    {
        _tracker.Begin(1, 1, 100);
        _tracker.SetExtracting(1);
        _tracker.ReportExtraction(1, 42);

        var extracting = _tracker.Get(1)!;
        Assert.Equal(DownloadPhase.Extracting, extracting.Phase);
        Assert.Equal(42, extracting.ExtractPercent);
        Assert.Equal(0, extracting.BytesPerSecond);
        Assert.Null(extracting.EtaSeconds);

        _tracker.SetMoving(1);
        var moving = _tracker.Get(1)!;
        Assert.Equal(DownloadPhase.Moving, moving.Phase);
        Assert.Null(moving.ExtractPercent);
    }

    [Fact]
    public void End_ClearsTheEntryAndLateReportsAreIgnored()
    {
        _tracker.Begin(1, 1, 100);
        _tracker.End(1);
        _tracker.ReportBytes(1, 50);
        _tracker.SetMoving(1);

        Assert.Null(_tracker.Get(1));
    }

    [Fact]
    public void Tasks_AreTrackedIndependently()
    {
        _tracker.Begin(1, 1, 100);
        _tracker.Begin(2, 3, 300);
        _tracker.End(1);

        Assert.Null(_tracker.Get(1));
        Assert.Equal(3, _tracker.Get(2)!.PartCount);
    }

    [Fact]
    public void ReportBytes_IgnoresATotalBelowTheLastOne()
    {
        _tracker.Begin(1, 1, 10_000);
        _now = 0;
        _tracker.ReportBytes(1, 1_000);
        _now = 2_000;
        _tracker.ReportBytes(1, 3_000);
        _now = 2_600;
        _tracker.ReportBytes(1, 2_500);

        var state = _tracker.Get(1)!;
        Assert.Equal(3_000, state.BytesDone);
        Assert.Equal(1_000, state.BytesPerSecond);
    }

    [Fact]
    public void ReportBytes_ToleratesConcurrentOutOfOrderReports()
    {
        _tracker.Begin(1, 1, 1_000_000);

        Parallel.For(1, 1_001, i => _tracker.ReportBytes(1, i * 1_000L));

        Assert.Equal(1_000_000, _tracker.Get(1)!.BytesDone);
    }

    [Fact]
    public void ResetBytes_LowersTheTotalAndForgetsTheOldSpeed()
    {
        _tracker.Begin(1, 1, 10_000);
        _now = 0;
        _tracker.ReportBytes(1, 1_000);
        _now = 2_000;
        _tracker.ReportBytes(1, 5_000);

        _tracker.ResetBytes(1, 2_000);

        var state = _tracker.Get(1)!;
        Assert.Equal(2_000, state.BytesDone);
        Assert.Equal(0, state.BytesPerSecond);
    }
}
