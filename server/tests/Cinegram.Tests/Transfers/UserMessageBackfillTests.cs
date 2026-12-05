using Cinegram.Data.Migrations;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Cinegram.Data;
using Cinegram.Tests.Data;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class UserMessageBackfillTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-backfill-test-").FullName;
    private readonly FakeHistory _history = new();
    private IDbContextFactory<CinegramDb> _db = null!;
    private ScanWatermarkFile _watermark = null!;
    private UserMessageBackfill _backfill = null!;
    private int _collectionId;

    public async Task InitializeAsync()
    {
        var path = Path.Combine(_dir, "database.db");
        CinegramDbTests.CreateBackendDatabase(path, Baseline.LegacyAlembicRevision);
        _db = new PooledDbContextFactory(path);
        _watermark = new ScanWatermarkFile(Path.Combine(_dir, "watermark"));
        _backfill = new UserMessageBackfill(_history, _db, _watermark);

        await using var db = await _db.CreateDbContextAsync();
        var collection = new Collection { Name = "c" };
        db.Collections.Add(collection);
        await db.SaveChangesAsync();
        _collectionId = collection.Id;
    }

    public Task DisposeAsync()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Run_WithoutAnAccountDoesNothing()
    {
        _history.Available = false;
        await AddFile(1, 100);

        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.Equal(BackfillOutcome.NoAccount, result.Outcome);
        Assert.Equal(0, _history.Calls);
        Assert.Null(await UserMessageOf(1));
    }

    [Fact]
    public async Task Run_FirstPassReadsTheWholeChatAndFillsMatchingRows()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 100);
        await AddFile(2, 300);

        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.True(result.Full);
        Assert.Equal(3, result.Scanned);
        Assert.Equal(2, result.Updated);
        Assert.Equal(0, result.StillMissing);
        Assert.Equal(100, await UserMessageOf(1));
        Assert.Equal(300, await UserMessageOf(2));
        Assert.Equal(300, _watermark.Read());
    }

    [Fact]
    public async Task Run_IncrementalPassStopsAtTheWatermark()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 100);
        await _backfill.RunAsync(full: false, CancellationToken.None);

        _history.Chat(500, 400, 300, 200, 100);
        _history.Calls = 0;
        await AddFile(2, 400);
        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.False(result.Full);
        Assert.Equal(2, _history.Calls);
        Assert.Equal(1, result.Updated);
        Assert.Equal(400, await UserMessageOf(2));
        Assert.Equal(500, _watermark.Read());
    }

    [Fact]
    public async Task Run_FullPassIgnoresTheWatermark()
    {
        _watermark.Write(1000);
        _history.Chat(300, 200, 100);
        await AddFile(1, 100);

        var result = await _backfill.RunAsync(full: true, CancellationToken.None);

        Assert.Equal(3, result.Scanned);
        Assert.Equal(100, await UserMessageOf(1));
    }

    [Fact]
    public async Task Run_LeavesSavedRowsAndRowsThatAlreadyHaveAMessageAlone()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 100, storagePeer: "saved");
        await AddFile(2, 200, userMessageId: 7);

        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.Equal(0, result.Updated);
        Assert.Null(await UserMessageOf(1));
        Assert.Equal(7, await UserMessageOf(2));
    }

    [Fact]
    public async Task Run_CountsRowsWhoseDocumentIsNotInTheChatAsStillMissing()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 100);
        await AddFile(2, 999);

        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.Equal(1, result.Updated);
        Assert.Equal(1, result.StillMissing);
    }

    [Fact]
    public async Task Run_DoesNotAdvanceTheWatermarkWhenReadingFails()
    {
        _history.Chat(300, 200, 100);
        _history.FailAfterPages = 1;
        await AddFile(1, 100);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _backfill.RunAsync(full: false, CancellationToken.None));

        Assert.Null(_watermark.Read());
        Assert.Null(await UserMessageOf(1));
    }

    [Fact]
    public async Task RunAtStartup_SwallowsFailures()
    {
        _history.Chat(300);
        _history.FailAfterPages = 0;
        await AddFile(1, 100);

        await _backfill.RunAtStartupAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Run_SkipsReadingWhenNothingIsMissing()
    {
        _history.Chat(300, 200, 100);

        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.Equal(BackfillOutcome.Completed, result.Outcome);
        Assert.Equal(0, _history.Calls);
    }

    [Fact]
    public async Task Run_FindsRowsBelowTheWatermarkByTheirDate()
    {
        _history.Chat(300, 200, 100, 50);
        await AddFile(1, 300);
        await _backfill.RunAsync(full: false, CancellationToken.None);

        await AddFile(2, 100, createdAt: FakeHistory.DateOf(100));
        var result = await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.Equal(1, result.Updated);
        Assert.Equal(0, result.StillMissing);
        Assert.Equal(100, await UserMessageOf(2));
        Assert.Equal(1, _history.DateCalls);
    }

    [Fact]
    public async Task Run_DoesNotRetryADateLookupThatFoundNothing()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 300);
        await _backfill.RunAsync(full: false, CancellationToken.None);
        await AddFile(2, 999, createdAt: FakeHistory.DateOf(100));

        var first = await _backfill.RunAsync(full: false, CancellationToken.None);
        var calls = _history.DateCalls;
        await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.Equal(1, first.StillMissing);
        Assert.True(calls > 0);
        Assert.Equal(calls, _history.DateCalls);
        Assert.Null(await UserMessageOf(2));
    }

    [Fact]
    public async Task Run_RetriesRowsTheLookupPageCapSkipped()
    {
        var ids = Enumerable.Range(1, 30).Select(i => i * 1000).ToArray();
        _history.Chat([.. ids.Reverse(), 1]);
        await AddFile(1, 1);
        await _backfill.RunAsync(full: false, CancellationToken.None);

        _history.Chat(2000000);
        foreach (var i in Enumerable.Range(1, 25))
            await AddFile(100 + i, 5000000 + i, createdAt: FakeHistory.DateOf(1000000 + i * 10));

        await _backfill.RunAsync(full: false, CancellationToken.None);
        var first = _history.DateCalls;
        await _backfill.RunAsync(full: false, CancellationToken.None);

        Assert.True(first > 0 && first < 25);
        Assert.True(_history.DateCalls > first);
    }

    [Fact]
    public async Task Resolve_RunsAPassAndReturnsTheIdsItFilled()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 200);
        var id = await FileIdOf(1);

        var resolved = await _backfill.ResolveAsync([id], TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Equal(200, resolved[id]);
    }

    [Fact]
    public async Task Resolve_WaitsForAPassAlreadyRunning()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 200);
        var id = await FileIdOf(1);
        _history.Gate = new TaskCompletionSource();
        var running = _backfill.RunAsync(full: false, CancellationToken.None);

        var resolving = _backfill.ResolveAsync([id], TimeSpan.FromSeconds(10), CancellationToken.None);
        await Task.Delay(100);
        Assert.False(resolving.IsCompleted);

        _history.Gate.SetResult();
        await running;
        var resolved = await resolving;

        Assert.Equal(200, resolved[id]);
    }

    [Fact]
    public async Task Resolve_GivesUpAfterTheTimeoutAndLeavesTheRowsToTheBot()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 200);
        var id = await FileIdOf(1);
        _history.Gate = new TaskCompletionSource();

        var resolved = await _backfill.ResolveAsync([id], TimeSpan.FromMilliseconds(100), CancellationToken.None);

        Assert.Empty(resolved);
        _history.Gate.SetResult();
        await _backfill.RunAsync(full: false, CancellationToken.None, waitIfRunning: true);
    }

    [Fact]
    public async Task Resolve_ReturnsNothingWhenThePassFails()
    {
        _history.Chat(300);
        _history.FailAfterPages = 0;
        await AddFile(1, 300);

        var resolved = await _backfill.ResolveAsync([await FileIdOf(1)], TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Empty(resolved);
    }

    [Fact]
    public async Task Resolve_WithoutAnAccountReturnsNothingAndReadsNothing()
    {
        _history.Available = false;
        await AddFile(1, 200);

        var resolved = await _backfill.ResolveAsync([await FileIdOf(1)], TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Empty(resolved);
        Assert.Equal(0, _history.Calls);
    }

    [Fact]
    public async Task Scheduler_CoalescesSignalsIntoOnePass()
    {
        _history.Chat(300, 200, 100);
        await AddFile(1, 200);
        using var scheduler = new UserMessageBackfillScheduler(_backfill, TimeSpan.FromMilliseconds(200));

        for (var i = 0; i < 5; i++)
        {
            scheduler.FileAdded();
            await Task.Delay(30);
        }

        Assert.Equal(0, _history.Calls);
        await WaitUntil(async () => await UserMessageOf(1) == 200);
        await Task.Delay(400);

        Assert.Equal(3, _history.Calls);
    }

    [Fact]
    public async Task Scheduler_WithoutAnAccountIsSilent()
    {
        _history.Available = false;
        await AddFile(1, 200);
        using var scheduler = new UserMessageBackfillScheduler(_backfill, TimeSpan.FromMilliseconds(20));

        scheduler.FileAdded();
        await Task.Delay(200);

        Assert.Equal(0, _history.Calls);
        Assert.Null(await UserMessageOf(1));
    }

    private static async Task WaitUntil(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 100 && !await condition(); i++)
            await Task.Delay(50);
    }

    private async Task<int> FileIdOf(int messageId)
    {
        await using var db = await _db.CreateDbContextAsync();
        return (await db.Files.SingleAsync(f => f.MessageId == messageId)).Id;
    }

    private async Task AddFile(int messageId, long documentId, string storagePeer = "bot", int? userMessageId = null,
        DateTime? createdAt = null)
    {
        await using var db = await _db.CreateDbContextAsync();
        db.Files.Add(new TelegramFile
        {
            MessageId = messageId, DocumentId = documentId, Filename = $"f{messageId}", CollectionId = _collectionId,
            StoragePeer = storagePeer, UserMessageId = userMessageId, CreatedAt = createdAt ?? DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    private async Task<int?> UserMessageOf(int messageId)
    {
        await using var db = await _db.CreateDbContextAsync();
        return (await db.Files.SingleAsync(f => f.MessageId == messageId)).UserMessageId;
    }

    private sealed class PooledDbContextFactory(string path) : IDbContextFactory<CinegramDb>
    {
        public CinegramDb CreateDbContext() =>
            new(new DbContextOptionsBuilder<CinegramDb>().UseSqlite(CinegramDb.ConnectionString(path)).Options);
    }

    /// <summary>A chat whose message id doubles as its document id, paged newest first.</summary>
    private sealed class FakeHistory : IBotChatHistory
    {
        private List<int> _ids = [];

        public bool Available { get; set; } = true;
        public int Calls { get; set; }
        public int? FailAfterPages { get; set; }
        public int DateCalls { get; set; }
        public TaskCompletionSource? Gate { get; set; }

        public bool IsAvailable => Available;

        public static DateTime DateOf(int id) => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(id);

        public Task<HistoryPage> GetPageBeforeDateAsync(DateTime beforeUtc, int limit, CancellationToken ct)
        {
            DateCalls++;
            var page = _ids.Where(id => DateOf(id) < beforeUtc).Take(2).ToList();
            return Task.FromResult(page.Count == 0
                ? HistoryPage.Empty
                : new HistoryPage(page.Select(id => new ChatDocument(id, id)).ToList(), page.Count, page.Max(), page.Min()));
        }

        public void Chat(params int[] idsNewestFirst) => _ids = [.. idsNewestFirst];

        public async Task<HistoryPage> GetPageAsync(int offsetId, int limit, CancellationToken ct)
        {
            if (Gate is { } gate) await gate.Task;
            if (FailAfterPages is { } allowed && Calls >= allowed)
                throw new InvalidOperationException("Telegram failed");
            Calls++;

            var page = _ids.Where(id => offsetId == 0 || id < offsetId).Take(2).ToList();
            return page.Count == 0
                ? HistoryPage.Empty
                : new HistoryPage(page.Select(id => new ChatDocument(id, id)).ToList(), page.Count, page.Max(), page.Min());
        }
    }
}
