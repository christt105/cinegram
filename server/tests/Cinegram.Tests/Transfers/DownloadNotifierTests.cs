using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class DownloadNotifierTests
{
    private const long Gb = 1024L * 1024 * 1024;

    private readonly FakeDownloadNoticeSender _sender = new();
    private readonly DownloadNotifier _notifier;

    public DownloadNotifierTests()
    {
        _notifier = new DownloadNotifier(new DownloadNoticeTracker(), _sender);
    }

    private static DownloadJob Movie(int id, string title, long size) => new()
    {
        TaskId = id, MediaType = "movie", Title = title, Year = 2021, Quality = "1080p",
        Files = [new DownloadFileItem { Filename = "m.mkv", Filesize = size }],
    };

    private static DownloadJob Episode(int id, int episode, long size = Gb, int season = 2, int series = 7) => new()
    {
        TaskId = id, MediaType = "tv", Title = "Breaking Bad", SeriesId = series, SeasonNumber = season,
        EpisodeNumber = episode, Quality = "1080p",
        Files = [new DownloadFileItem { Filename = "e.mkv", Filesize = size }],
    };

    private static DownloadJob Pack(int id) => new()
    {
        TaskId = id, MediaType = "tv", Title = "Breaking Bad", SeriesId = 7, SeasonNumber = 2, Quality = "1080p",
        Files = [new DownloadFileItem { Filename = "p.rar", Filesize = 4 * Gb }],
    };

    [Fact]
    public async Task Movie_IsAnnouncedWhenItCompletes()
    {
        var job = Movie(1, "Spider-Man: No Way Home", (long)(12.3 * Gb));
        _notifier.Claimed(job);
        await _notifier.CompletedAsync(job, 1);

        Assert.Equal(["send 100: ✅ Spider-Man: No Way Home (2021) 1080p is ready (12.3 GB)"], _sender.Log);
    }

    [Fact]
    public async Task Movies_AreAnnouncedOneByOne()
    {
        var jobs = new[] { Movie(1, "A", Gb), Movie(2, "B", Gb), Movie(3, "C", Gb) };
        foreach (var j in jobs) _notifier.Claimed(j);
        await _notifier.CompletedAsync(jobs[0], 1);
        Assert.Single(_sender.Log);
        await _notifier.CompletedAsync(jobs[1], 1);
        await _notifier.CompletedAsync(jobs[2], 1);
        Assert.Equal(3, _sender.Log.Count);
    }

    [Fact]
    public async Task LoneEpisode_SendsOnlyTheFinalMessage()
    {
        var job = Episode(1, 5, (long)(1.4 * Gb));
        _notifier.Claimed(job);
        await _notifier.CompletedAsync(job, 1);

        Assert.Equal(["send 100: ✅ Breaking Bad S02E05 is ready (1.4 GB)"], _sender.Log);
    }

    [Fact]
    public async Task SeasonPack_CountsEpisodesFromPlacements()
    {
        var job = Pack(1);
        _notifier.Claimed(job);
        await _notifier.CompletedAsync(job, 8);

        Assert.Equal(["send 100: ✅ Breaking Bad S02 is ready (8 episodes, 4.0 GB)"], _sender.Log);
    }

    [Fact]
    public async Task Season_SendsProgressEditsItAndReplacesItWithTheFinalMessage()
    {
        var jobs = Enumerable.Range(1, 3).Select(i => Episode(i, i)).ToList();
        jobs.ForEach(_notifier.Claimed);

        await _notifier.CompletedAsync(jobs[0], 1);
        await _notifier.CompletedAsync(jobs[1], 1);
        await _notifier.CompletedAsync(jobs[2], 1);

        Assert.Equal(
        [
            "send 100: 📺 Breaking Bad S02: 1/3 ready",
            "edit 100: 📺 Breaking Bad S02: 2/3 ready",
            "delete 100",
            "send 101: ✅ Breaking Bad S02 is complete (3 episodes, 3.0 GB)",
        ], _sender.Log);
    }

    [Fact]
    public async Task FailureInSeason_IsAnnouncedAtOnceAndCountedInTheFinalMessage()
    {
        var jobs = Enumerable.Range(1, 3).Select(i => Episode(i, i)).ToList();
        jobs.ForEach(_notifier.Claimed);

        await _notifier.CompletedAsync(jobs[0], 1);
        await _notifier.FailedAsync(jobs[1], "disk <full>");
        await _notifier.CompletedAsync(jobs[2], 1);

        Assert.Equal(
        [
            "send 100: 📺 Breaking Bad S02: 1/3 ready",
            "send 101: ❌ Failed to download Breaking Bad S02E02: disk &lt;full&gt;",
            "delete 100",
            "send 102: ⚠️ Breaking Bad S02: 2/3 ready, 1 failed",
        ], _sender.Log);
    }

    [Fact]
    public async Task Failure_TruncatesLongErrors()
    {
        var job = Movie(1, "A", Gb);
        _notifier.Claimed(job);
        await _notifier.FailedAsync(job, new string('x', 1000));

        Assert.True(_sender.Log[0].Length < 400);
    }

    [Fact]
    public async Task AllFailedSeason_SendsOnlyFailureNotices()
    {
        var jobs = Enumerable.Range(1, 2).Select(i => Episode(i, i)).ToList();
        jobs.ForEach(_notifier.Claimed);

        await _notifier.FailedAsync(jobs[0], "a");
        await _notifier.FailedAsync(jobs[1], "b");

        Assert.Equal(2, _sender.Log.Count);
        Assert.All(_sender.Log, l => Assert.Contains("❌", l));
    }

    [Fact]
    public async Task Cancellation_ShrinksTheGroupAndMayResolveIt()
    {
        var jobs = Enumerable.Range(1, 3).Select(i => Episode(i, i)).ToList();
        jobs.ForEach(_notifier.Claimed);

        await _notifier.CompletedAsync(jobs[0], 1);
        await _notifier.CompletedAsync(jobs[1], 1);
        await _notifier.CancelledAsync(jobs[2]);

        Assert.Equal(
        [
            "send 100: 📺 Breaking Bad S02: 1/3 ready",
            "edit 100: 📺 Breaking Bad S02: 2/3 ready",
            "delete 100",
            "send 101: ✅ Breaking Bad S02 is complete (2 episodes, 2.0 GB)",
        ], _sender.Log);
    }

    [Fact]
    public async Task CancellingEveryTask_SendsNothing()
    {
        var job = Episode(1, 1);
        _notifier.Claimed(job);
        await _notifier.CancelledAsync(job);

        Assert.Empty(_sender.Log);
    }

    [Fact]
    public async Task TaskClaimedWhileTheGroupIsActive_RaisesTheTotal()
    {
        var first = Episode(1, 1);
        var second = Episode(2, 2);
        var late = Episode(3, 3);
        _notifier.Claimed(first);
        _notifier.Claimed(second);

        await _notifier.CompletedAsync(first, 1);
        _notifier.Claimed(late);
        await _notifier.CompletedAsync(second, 1);

        Assert.Equal("edit 100: 📺 Breaking Bad S02: 2/3 ready", _sender.Log[1]);
    }

    [Fact]
    public async Task FailedEpisodeRetriedWhileTheGroupIsActive_IsCountedOnce()
    {
        var jobs = new[] { Episode(1, 1), Episode(2, 2), Episode(3, 3) };
        foreach (var j in jobs) _notifier.Claimed(j);
        await _notifier.FailedAsync(jobs[0], "boom");
        await _notifier.CompletedAsync(jobs[1], 1);

        _notifier.Claimed(jobs[0]);
        await _notifier.CompletedAsync(jobs[2], 1);
        await _notifier.CompletedAsync(jobs[0], 1);

        Assert.Equal("send 102: ✅ Breaking Bad S02 is complete (3 episodes, 3.0 GB)", _sender.Log[^1]);
        Assert.Contains("edit 101: 📺 Breaking Bad S02: 2/3 ready", _sender.Log);
    }

    [Fact]
    public async Task LaterTaskOfAFinishedSeason_StartsANewGroup()
    {
        var first = Episode(1, 1);
        _notifier.Claimed(first);
        await _notifier.CompletedAsync(first, 1);

        var again = Episode(2, 1);
        _notifier.Claimed(again);
        await _notifier.CompletedAsync(again, 1);

        Assert.Equal(2, _sender.Log.Count);
        Assert.All(_sender.Log, l => Assert.Contains("S02E01 is ready", l));
    }

    [Fact]
    public async Task DifferentSeasons_AreTrackedSeparately()
    {
        var a = Episode(1, 1, season: 1);
        var b = Episode(2, 1, season: 2);
        var c = Episode(3, 2, season: 1);
        new[] { a, b, c }.ToList().ForEach(_notifier.Claimed);

        await _notifier.CompletedAsync(a, 1);
        await _notifier.CompletedAsync(b, 1);

        Assert.Equal("send 100: 📺 Breaking Bad S01: 1/2 ready", _sender.Log[0]);
        Assert.Equal("send 101: ✅ Breaking Bad S02E01 is ready (1.0 GB)", _sender.Log[1]);
    }

    [Fact]
    public async Task FailedEdit_FallsBackToANewTrackedProgressMessage()
    {
        var jobs = Enumerable.Range(1, 3).Select(i => Episode(i, i)).ToList();
        jobs.ForEach(_notifier.Claimed);

        await _notifier.CompletedAsync(jobs[0], 1);
        _sender.FailEdits = true;
        await _notifier.CompletedAsync(jobs[1], 1);
        _sender.FailEdits = false;
        await _notifier.CompletedAsync(jobs[2], 1);

        Assert.Equal(
        [
            "send 100: 📺 Breaking Bad S02: 1/3 ready",
            "send 101: 📺 Breaking Bad S02: 2/3 ready",
            "delete 101",
            "send 102: ✅ Breaking Bad S02 is complete (3 episodes, 3.0 GB)",
        ], _sender.Log);
    }

    [Fact]
    public async Task TelegramErrors_DoNotPropagate()
    {
        _sender.FailAll = true;
        var movie = Movie(1, "A", Gb);
        var jobs = Enumerable.Range(2, 2).Select(i => Episode(i, i)).ToList();
        jobs.ForEach(_notifier.Claimed);

        await _notifier.CompletedAsync(movie, 1);
        await _notifier.CompletedAsync(jobs[0], 1);
        await _notifier.FailedAsync(jobs[1], "boom");

        Assert.Empty(_sender.Log);
    }
}
