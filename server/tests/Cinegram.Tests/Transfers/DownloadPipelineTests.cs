using Cinegram.Transfers;
using Xunit;

namespace Cinegram.Tests.Transfers;

public class DownloadPipelineTests
{
    private const long Gb = 1_000_000_000L;
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private long _free = 1_000 * Gb;

    private DownloadPipeline Pipeline(long reserve = 10 * Gb) =>
        new(new DownloadSpaceGuard(_ => Interlocked.Read(ref _free), reserve), Poll);

    private sealed class Probe
    {
        public readonly TaskCompletionSource Downloaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource FinishStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource ReleaseFinish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource FinishDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Abandoned;
        public bool DownloadResult = true;
        public bool DownloadStarted;

        public Task<bool> Enter(DownloadPipeline pipeline, long size, CancellationToken ct = default) =>
            pipeline.EnterAsync("temp", size,
                download: () =>
                {
                    DownloadStarted = true;
                    Downloaded.TrySetResult();
                    return Task.FromResult(DownloadResult);
                },
                finish: async () =>
                {
                    FinishStarted.SetResult();
                    await ReleaseFinish.Task.WaitAsync(ct);
                    FinishDone.SetResult();
                },
                abandon: () =>
                {
                    Interlocked.Increment(ref Abandoned);
                    return Task.CompletedTask;
                },
                ct);
    }

    private static async Task Within(Task task) => await task.WaitAsync(Patience);

    private static async Task StaysPending(Task task)
    {
        await Task.Delay(150);
        Assert.False(task.IsCompleted);
    }

    [Fact]
    public async Task TheNextTaskDownloadsWhileThePreviousOneFinishes()
    {
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();

        Assert.True(await first.Enter(pipeline, 10 * Gb));
        await Within(first.FinishStarted.Task);

        var secondEntered = second.Enter(pipeline, 10 * Gb);
        await Within(second.Downloaded.Task);
        Assert.False(first.FinishDone.Task.IsCompleted);

        first.ReleaseFinish.SetResult();
        Assert.True(await secondEntered.WaitAsync(Patience));
        second.ReleaseFinish.SetResult();
        await Within(second.FinishDone.Task);
    }

    [Fact]
    public async Task OnlyOneTaskFinishesAtATime()
    {
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();

        await first.Enter(pipeline, Gb);
        await Within(first.FinishStarted.Task);

        var secondEntered = second.Enter(pipeline, Gb);
        await Within(second.Downloaded.Task);
        await StaysPending(secondEntered);
        Assert.False(second.FinishStarted.Task.IsCompleted);

        first.ReleaseFinish.SetResult();
        Assert.True(await secondEntered.WaitAsync(Patience));
        await Within(second.FinishStarted.Task);
        second.ReleaseFinish.SetResult();
    }

    [Fact]
    public async Task OnlyOneTaskDownloadsAtATimeBecauseEnteringBlocksUntilItsDownloadEnds()
    {
        var pipeline = Pipeline();
        var downloadGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = pipeline.EnterAsync("temp", Gb, () => downloadGate.Task, () => Task.CompletedTask, () => Task.CompletedTask, default);

        await StaysPending(entered);
        downloadGate.SetResult(true);
        Assert.True(await entered.WaitAsync(Patience));
    }

    [Fact]
    public async Task ADownloadThatFailsNeverReachesTheFinishStage()
    {
        var pipeline = Pipeline();
        var probe = new Probe { DownloadResult = false };

        Assert.False(await probe.Enter(pipeline, Gb));
        Assert.False(probe.FinishStarted.Task.IsCompleted);
        Assert.False(pipeline.IsFinishing);
    }

    [Fact]
    public async Task WaitsForSpaceOnlyWhileAnotherTaskIsFinishing()
    {
        _free = 5 * Gb;
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();

        await first.Enter(pipeline, Gb);
        await Within(first.FinishStarted.Task);

        var secondEntered = second.Enter(pipeline, 10 * Gb);
        await StaysPending(secondEntered);
        Assert.False(second.DownloadStarted);

        Interlocked.Exchange(ref _free, 100 * Gb);
        await Within(second.Downloaded.Task);

        first.ReleaseFinish.SetResult();
        await Within(secondEntered);
        second.ReleaseFinish.SetResult();
    }

    [Fact]
    public async Task StartsAtOnceWithoutRoomWhenNothingIsFinishing()
    {
        _free = Gb;
        var probe = new Probe();

        var entered = probe.Enter(Pipeline(), 50 * Gb);
        await Within(probe.Downloaded.Task);
        Assert.True(await entered.WaitAsync(Patience));
        probe.ReleaseFinish.SetResult();
    }

    [Fact]
    public async Task StartsWhenTheFinishingTaskEndsEvenIfSpaceNeverGrows()
    {
        _free = 5 * Gb;
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();

        await first.Enter(pipeline, Gb);
        await Within(first.FinishStarted.Task);
        var secondEntered = second.Enter(pipeline, 10 * Gb);
        await StaysPending(secondEntered);

        first.ReleaseFinish.SetResult();
        await Within(second.Downloaded.Task);
        await Within(secondEntered);
        second.ReleaseFinish.SetResult();
    }

    [Fact]
    public async Task CancellingWhileWaitingForSpaceAbandonsOnlyThatTask()
    {
        _free = 5 * Gb;
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();
        using var cancel = new CancellationTokenSource();

        await first.Enter(pipeline, Gb);
        await Within(first.FinishStarted.Task);
        var secondEntered = second.Enter(pipeline, 10 * Gb, cancel.Token);
        await StaysPending(secondEntered);

        cancel.Cancel();
        Assert.False(await secondEntered.WaitAsync(Patience));
        Assert.Equal(1, second.Abandoned);
        Assert.False(second.DownloadStarted);
        Assert.Equal(0, first.Abandoned);
        Assert.False(first.FinishDone.Task.IsCompleted);

        first.ReleaseFinish.SetResult();
        await Within(first.FinishDone.Task);
    }

    [Fact]
    public async Task CancellingWhileWaitingForTheFinishStageAbandonsTheDownloadedTask()
    {
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();
        using var cancel = new CancellationTokenSource();

        await first.Enter(pipeline, Gb);
        await Within(first.FinishStarted.Task);
        var secondEntered = second.Enter(pipeline, Gb, cancel.Token);
        await Within(second.Downloaded.Task);

        cancel.Cancel();
        Assert.False(await secondEntered.WaitAsync(Patience));
        Assert.Equal(1, second.Abandoned);
        Assert.False(second.FinishStarted.Task.IsCompleted);
        Assert.True(pipeline.IsFinishing);

        first.ReleaseFinish.SetResult();
        await Within(first.FinishDone.Task);
    }

    [Fact]
    public async Task CancellingTheFinishingTaskLeavesTheDownloadingOneRunning()
    {
        var pipeline = Pipeline();
        var first = new Probe();
        var second = new Probe();
        using var cancelFirst = new CancellationTokenSource();

        await first.Enter(pipeline, Gb, cancelFirst.Token);
        await Within(first.FinishStarted.Task);
        var secondEntered = second.Enter(pipeline, Gb);
        await Within(second.Downloaded.Task);

        cancelFirst.Cancel();
        Assert.True(await secondEntered.WaitAsync(Patience));
        Assert.Equal(0, second.Abandoned);
        Assert.False(first.FinishDone.Task.IsCompleted);
        second.ReleaseFinish.SetResult();
    }

    [Fact]
    public async Task AFinishStageThatThrowsStillFreesTheSlot()
    {
        var pipeline = Pipeline();
        await pipeline.EnterAsync("temp", Gb, () => Task.FromResult(true), () => throw new InvalidOperationException("boom"), () => Task.CompletedTask, default);

        var next = new Probe();
        Assert.True(await next.Enter(pipeline, Gb).WaitAsync(Patience));
        next.ReleaseFinish.SetResult();
    }

    [Fact]
    public void RequiredSpaceCountsTwiceTheNextTaskThePendingOutputOfTheFinishingOneAndTheReserve()
    {
        var guard = new DownloadSpaceGuard(_ => 0, 20 * Gb);
        Assert.Equal(2 * 8 * Gb + 5 * Gb + 20 * Gb, guard.RequiredBytes(8 * Gb, 5 * Gb));
    }

    [Fact]
    public void FreeSpaceCanBeReadForAFolderThatDoesNotExistYet()
    {
        Assert.True(DownloadSpaceGuard.FreeBytesOf(Path.Combine(Path.GetTempPath(), "cinegram-missing", "a", "b")) > 0);
    }

    [Fact]
    public void TheReserveComesFromTheEnvironment()
    {
        Assert.Equal(TransferTuning.DefaultDownloadSpaceReserveBytes, TransferTuning.Read(_ => null).DownloadSpaceReserveBytes);
        Assert.Equal(7 * Gb, TransferTuning.Read(n => n == "DOWNLOAD_SPACE_RESERVE_GB" ? "7" : null).DownloadSpaceReserveBytes);
        Assert.Equal(TransferTuning.DefaultDownloadSpaceReserveBytes, TransferTuning.Read(n => n == "DOWNLOAD_SPACE_RESERVE_GB" ? "x" : null).DownloadSpaceReserveBytes);
    }
}
