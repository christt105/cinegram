using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>
/// Fills <c>file.user_message_id</c> for bot-stored rows by reading the account's history with the
/// bot and matching on document id, so downloads can take the faster account route. A pass reads
/// only the messages newer than the watermark left by the last completed one; the first pass, or a
/// <c>full</c> one, reads the whole chat. Passes never overlap.
/// </summary>
public sealed class UserMessageBackfill
{
    public const int PageSize = 100;
    public const int UpdateBatchSize = 500;

    private readonly IBotChatHistory _history;
    private readonly IDbContextFactory<CinegramDb> _db;
    private readonly ScanWatermarkFile _watermark;
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly UserMessageDateLookup _lookup;
    private readonly HashSet<int> _lookedUp = [];

    public UserMessageBackfill(IBotChatHistory history, IDbContextFactory<CinegramDb> db, DataPaths paths)
        : this(history, db, new ScanWatermarkFile(paths.UserMessageScanWatermark))
    {
    }

    public UserMessageBackfill(IBotChatHistory history, IDbContextFactory<CinegramDb> db, ScanWatermarkFile watermark)
    {
        _history = history;
        _lookup = new UserMessageDateLookup(history);
        _db = db;
        _watermark = watermark;
    }

    /// <summary>
    /// The pass run once after the account session is restored. Without an account it does
    /// nothing, and a failure is only logged.
    /// </summary>
    public async Task RunAtStartupAsync(CancellationToken ct)
    {
        try
        {
            await RunAsync(full: false, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Error("[UserMessageBackfill] Pass failed", ex);
        }
    }

    /// <summary>
    /// Runs a pass. When another one is running it returns <see cref="BackfillOutcome.AlreadyRunning"/>,
    /// or with <paramref name="waitIfRunning"/> waits for it to finish and runs after it.
    /// </summary>
    public async Task<BackfillResult> RunAsync(bool full, CancellationToken ct, bool waitIfRunning = false)
    {
        if (!_history.IsAvailable)
            return BackfillResult.NoAccount;

        if (waitIfRunning)
            await _running.WaitAsync(ct);
        else if (!await _running.WaitAsync(0, ct))
            return BackfillResult.AlreadyRunning;

        try
        {
            return await PassAsync(full, ct);
        }
        finally
        {
            _running.Release();
        }
    }

    /// <summary>
    /// Makes sure the given rows have their account message id before a download picks its route:
    /// runs an incremental pass (after the one in progress, if any) and returns the ids now known.
    /// The pass keeps going if <paramref name="timeout"/> runs out; rows still missing, a failure
    /// or no account session simply give an empty or partial result.
    /// </summary>
    public async Task<Dictionary<int, int>> ResolveAsync(
        IReadOnlyCollection<int> fileIds, TimeSpan timeout, CancellationToken ct)
    {
        var resolved = new Dictionary<int, int>();
        if (fileIds.Count == 0 || !_history.IsAvailable)
            return resolved;

        try
        {
            var pass = RunAsync(full: false, CancellationToken.None, waitIfRunning: true);
            await pass.WaitAsync(timeout, ct);

            await using var db = await _db.CreateDbContextAsync(ct);
            var ids = fileIds.ToList();
            var rows = await db.Set<TelegramFile>().AsNoTracking()
                .Where(f => ids.Contains(f.Id) && f.UserMessageId != null)
                .Select(f => new { f.Id, UserMessageId = f.UserMessageId!.Value })
                .ToListAsync(ct);
            foreach (var row in rows)
                resolved[row.Id] = row.UserMessageId;
        }
        catch (TimeoutException)
        {
            Log.Info($"[UserMessageBackfill] Gave up waiting for a pass after {timeout.TotalSeconds:0}s, using the bot.");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Error("[UserMessageBackfill] Pass before a download failed, using the bot", ex);
        }

        return resolved;
    }

    private async Task<BackfillResult> PassAsync(bool full, CancellationToken ct)
    {
        var started = Stopwatch.StartNew();
        var missing = await LoadMissingAsync(ct);
        if (missing.Count == 0)
            return new BackfillResult(BackfillOutcome.Completed, full, 0, 0, 0, 0);

        var stopAt = full ? null : _watermark.Read();
        var isFull = stopAt is null;

        var documents = new List<ChatDocument>();
        var scanned = 0;
        var newest = 0;
        var offsetId = 0;
        while (true)
        {
            var page = await _history.GetPageAsync(offsetId, PageSize, ct);
            if (page.MessageCount == 0) break;

            scanned += page.MessageCount;
            documents.AddRange(page.Documents);
            newest = Math.Max(newest, page.NewestMessageId);

            if (offsetId != 0 && page.OldestMessageId >= offsetId) break;
            offsetId = page.OldestMessageId;
            if (stopAt is { } known && offsetId <= known) break;
        }

        var updates = UserMessageMatcher.Match(documents, missing);
        var updated = await ApplyAsync(updates, ct);

        if (!isFull)
        {
            var matched = updates.Select(u => u.FileId).ToHashSet();
            var behind = missing.Where(m => !matched.Contains(m.FileId) && !_lookedUp.Contains(m.FileId)).ToList();
            if (behind.Count > 0)
            {
                var (found, read) = await _lookup.ReadAroundAsync(behind, ct);
                foreach (var row in behind) _lookedUp.Add(row.FileId);
                var extra = UserMessageMatcher.Match(found, behind);
                updated += await ApplyAsync(extra, ct);
                updates.AddRange(extra);
                scanned += read;
            }
        }
        if (newest > 0)
            _watermark.Write(Math.Max(newest, stopAt ?? 0));

        var result = new BackfillResult(BackfillOutcome.Completed, isFull, scanned, updates.Count, updated,
            missing.Count - updated);
        Log.Info($"[UserMessageBackfill] {(isFull ? "Full" : "Incremental")} pass: scanned {result.Scanned} messages, " +
                 $"matched {result.Matched}, updated {result.Updated}, still missing {result.StillMissing}, " +
                 $"took {started.Elapsed.TotalSeconds:0.#}s.");
        return result;
    }

    private async Task<List<MissingUserMessage>> LoadMissingAsync(CancellationToken ct)
    {
        await using var db = await _db.CreateDbContextAsync(ct);
        return await db.Set<TelegramFile>()
            .Where(f => f.UserMessageId == null && f.DocumentId != null && f.StoragePeer == "bot")
            .Select(f => new MissingUserMessage(f.Id, f.DocumentId!.Value, f.CreatedAt))
            .ToListAsync(ct);
    }

    private async Task<int> ApplyAsync(List<UserMessageUpdate> updates, CancellationToken ct)
    {
        var updated = 0;
        foreach (var batch in updates.Chunk(UpdateBatchSize))
        {
            await using var db = await _db.CreateDbContextAsync(ct);
            var byId = batch.ToDictionary(u => u.FileId, u => u.UserMessageId);
            var ids = byId.Keys.ToList();
            var rows = await db.Set<TelegramFile>()
                .Where(f => ids.Contains(f.Id) && f.UserMessageId == null && f.StoragePeer == "bot")
                .ToListAsync(ct);
            foreach (var row in rows)
                row.UserMessageId = byId[row.Id];

            updated += await db.SaveChangesAsync(ct);
        }

        return updated;
    }
}
