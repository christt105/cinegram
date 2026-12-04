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

    public UserMessageBackfill(IBotChatHistory history, IDbContextFactory<CinegramDb> db, DataPaths paths)
        : this(history, db, new ScanWatermarkFile(paths.UserMessageScanWatermark))
    {
    }

    public UserMessageBackfill(IBotChatHistory history, IDbContextFactory<CinegramDb> db, ScanWatermarkFile watermark)
    {
        _history = history;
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

    public async Task<BackfillResult> RunAsync(bool full, CancellationToken ct)
    {
        if (!_history.IsAvailable)
            return BackfillResult.NoAccount;

        if (!await _running.WaitAsync(0, ct))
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
            .Select(f => new MissingUserMessage(f.Id, f.DocumentId!.Value))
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
