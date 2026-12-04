using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Jellyfin;

namespace Cinegram.Health;

/// <summary>Reads the <see cref="StatusReport"/>. Only counts: every query is a single COUNT or GROUP BY.</summary>
public class SystemStatus(IDbContextFactory<CinegramDb> dbFactory, JellyfinStatusCheck jellyfin)
{
    /// <summary>The watched-file states the downloads page lists as pending.</summary>
    public static readonly string[] WatchedPendingStatuses = ["pending", "notified", "confirmed", "corrected"];

    public async Task<StatusReport> ReadAsync(CancellationToken ct = default)
    {
        var jellyfinCheck = jellyfin.GetAsync(ct);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var watched = await db.WatchedFiles.CountAsync(w => WatchedPendingStatuses.Contains(w.Status), ct);
        var downloads = Counts(await db.DownloadTasks.GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Status, g => g.Count, ct),
            "downloading");
        var uploads = Counts(await db.UploadTasks.GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Status, g => g.Count, ct),
            "uploading");
        var orphans = await db.Collections
            .CountAsync(c => c.MovieId == null && c.SeasonId == null && c.EpisodeId == null, ct);

        return new StatusReport(watched, downloads, uploads, orphans, await jellyfinCheck);
    }

    private static QueueCounts Counts(Dictionary<string, int> byStatus, string running) => new(
        byStatus.GetValueOrDefault(running),
        byStatus.GetValueOrDefault("pending"),
        byStatus.GetValueOrDefault("failed"));
}
