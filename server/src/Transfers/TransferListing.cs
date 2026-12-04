using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Jellyfin;

namespace Cinegram.Transfers;

/// <summary>
/// The download and upload tasks as the web lists them (<see cref="DownloadTaskView"/>,
/// <see cref="UploadTaskView"/>): the queue (pending, running and failed tasks) and the full
/// history, each with its size, queue position and the page it links to.
/// </summary>
public class TransferListing(
    IDbContextFactory<CinegramDb> dbFactory, JellyfinSettings jellyfin, JellyfinSeriesDirectory seriesDirectory,
    DownloadLiveTracker live)
{
    private static readonly string[] ActiveDownloadStatuses = ["pending", "downloading"];
    private static readonly string[] ActiveUploadStatuses = ["pending", "uploading"];
    private static readonly string[] QueueDownloadStatuses = ["pending", "downloading", "failed"];
    private static readonly string[] QueueUploadStatuses = ["pending", "uploading", "failed"];

    public Task<List<DownloadTaskView>> DownloadQueueAsync(CancellationToken ct = default) =>
        DownloadsAsync(queueOnly: true, ct);

    /// <summary>Every download task, oldest first, including those whose collection is gone.</summary>
    public Task<List<DownloadTaskView>> DownloadHistoryAsync(CancellationToken ct = default) =>
        DownloadsAsync(queueOnly: false, ct);

    public Task<List<UploadTaskView>> UploadQueueAsync(CancellationToken ct = default) =>
        UploadsAsync(queueOnly: true, ct);

    /// <summary>Every upload task, oldest first.</summary>
    public Task<List<UploadTaskView>> UploadHistoryAsync(CancellationToken ct = default) =>
        UploadsAsync(queueOnly: false, ct);

    private async Task<List<DownloadTaskView>> DownloadsAsync(bool queueOnly, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var query = db.DownloadTasks.AsNoTracking();
        if (queueOnly) query = query.Where(t => QueueDownloadStatuses.Contains(t.Status));
        var tasks = await query.OrderBy(t => t.Id).ToListAsync(ct);

        var collectionIds = tasks.Select(t => t.CollectionId).Distinct().ToList();
        var collections = await db.Collections.AsNoTracking()
            .Include(c => c.Movie)
            .Include(c => c.Episode!).ThenInclude(e => e.Season!).ThenInclude(s => s.Series)
            .Include(c => c.Season!).ThenInclude(s => s.Series)
            .Where(c => collectionIds.Contains(c.Id))
            .AsSplitQuery()
            .ToDictionaryAsync(c => c.Id, ct);
        if (queueOnly) tasks = tasks.Where(t => collections.ContainsKey(t.CollectionId)).ToList();

        var sizes = await db.Files.Where(f => collectionIds.Contains(f.CollectionId))
            .GroupBy(f => f.CollectionId)
            .Select(g => new { CollectionId = g.Key, Bytes = g.Sum(f => f.Filesize) })
            .ToDictionaryAsync(g => g.CollectionId, g => g.Bytes, ct);
        var positions = await ActiveDownloadPositionsAsync(db, ct);

        return tasks.Select(t => ToView(t, collections.GetValueOrDefault(t.CollectionId), sizes, positions)).ToList();
    }

    private static async Task<Dictionary<int, int>> ActiveDownloadPositionsAsync(CinegramDb db, CancellationToken ct)
    {
        var ids = await db.DownloadTasks.Where(t => ActiveDownloadStatuses.Contains(t.Status) && t.Collection != null)
            .OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(ct);
        return ids.Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index + 1);
    }

    private DownloadTaskView ToView(
        DownloadTask task, Collection? collection, Dictionary<int, long> sizes, Dictionary<int, int> positions)
    {
        var view = new DownloadTaskView
        {
            Id = task.Id,
            CollectionId = task.CollectionId,
            NameSuffix = task.NameSuffix,
            Status = task.Status,
            Progress = task.Progress,
            ErrorMessage = task.ErrorMessage,
            CreatedAt = task.CreatedAt,
            CompletedAt = task.CompletedAt,
            QueuePosition = positions.TryGetValue(task.Id, out var position) ? position : null,
            Live = task.Status == "downloading" ? DownloadLiveView.From(live.Get(task.Id)) : null,
        };
        if (collection is null) return view;

        view.Title = TransferTasks.QueueTitle(collection);
        view.Version = TransferTasks.QueueVersion(collection, view.Title);
        view.SizeBytes = sizes.GetValueOrDefault(collection.Id);

        if (collection.MovieId is { } movieId)
        {
            view.MediaType = "movie";
            view.MovieId = movieId;
            view.TitleMediaType = "movie";
            view.TmdbId = collection.Movie?.TmdbId;
        }
        else if (collection.EpisodeId is not null)
        {
            view.MediaType = "episode";
            view.SeriesId = collection.Episode?.Season?.SeriesId;
            view.SeasonNumber = collection.Episode?.Season?.SeasonNumber;
            view.EpisodeNumber = collection.Episode?.EpisodeNumber;
            view.TitleMediaType = "tv";
            view.TmdbId = collection.Episode?.Season?.Series?.TmdbId;
        }
        else if (collection.SeasonId is not null)
        {
            view.MediaType = "season";
            view.SeriesId = collection.Season?.SeriesId;
            view.SeasonNumber = collection.Season?.SeasonNumber;
            view.TitleMediaType = "tv";
            view.TmdbId = collection.Season?.Series?.TmdbId;
        }

        return view;
    }

    private async Task<List<UploadTaskView>> UploadsAsync(bool queueOnly, CancellationToken ct)
    {
        List<UploadTask> tasks;
        List<int> activeIds;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            var query = db.UploadTasks.AsNoTracking();
            if (queueOnly) query = query.Where(t => QueueUploadStatuses.Contains(t.Status));
            tasks = await query.OrderBy(t => t.Id).ToListAsync(ct);
            activeIds = await db.UploadTasks.Where(t => ActiveUploadStatuses.Contains(t.Status))
                .OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(ct);
        }

        var series = tasks.Any(t => t.MediaType == "series") ? await seriesDirectory.GetAsync(ct) : [];
        var sizes = new Dictionary<string, long?>();
        return tasks.Select(t =>
        {
            var seriesItem = t.MediaType == "series" ? JellyfinSeriesDirectory.SeriesFor(series, t.JellyfinId, t.TmdbId) : null;
            return new UploadTaskView
            {
                Id = t.Id,
                JellyfinId = t.JellyfinId,
                TmdbId = t.TmdbId,
                MediaType = t.MediaType,
                Path = t.Path,
                Title = t.Title,
                Year = t.Year,
                Status = t.Status,
                Progress = t.Progress,
                ErrorMessage = t.ErrorMessage,
                CreatedAt = t.CreatedAt,
                CompletedAt = t.CompletedAt,
                SizeBytes = Measure(t.Path, sizes),
                QueuePosition = activeIds.IndexOf(t.Id) is var index and >= 0 ? index + 1 : null,
                JellyfinLinkId = seriesItem?.Id ?? t.JellyfinId,
                SeriesTitle = seriesItem?.Name,
            };
        }).ToList();
    }

    private long? Measure(string reportedPath, Dictionary<string, long?> measured)
    {
        if (measured.TryGetValue(reportedPath, out var known)) return known;
        var bytes = UploadFiles.MeasureBytes(PathTranslator.Translate(reportedPath, jellyfin.PathMappings));
        measured[reportedPath] = bytes;
        return bytes;
    }
}
