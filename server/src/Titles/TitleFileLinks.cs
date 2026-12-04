using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Jellyfin;

namespace Cinegram.Titles;

/// <summary>
/// Links the Jellyfin files of a title with its catalogue collections: pairs the files the title
/// page asks about, and relinks the collections whose local path is missing on disk to the Jellyfin
/// file they were downloaded as. Relinking only writes the <c>local_path</c> column, never a file.
/// </summary>
public sealed class TitleFileLinks(
    IDbContextFactory<CinegramDb> dbFactory,
    JellyfinTitleClient? jellyfin,
    JellyfinSeriesDirectory seriesDirectory,
    JellyfinMovieDirectory movieDirectory,
    IReadOnlyList<PathMapping> pathMappings,
    Func<string, bool>? exists = null)
{
    private readonly Func<string, bool> _exists = exists ?? File.Exists;

    /// <summary>The Jellyfin path of a file translated into this container, null when not given.</summary>
    public string? Translate(string? reportedPath) =>
        string.IsNullOrWhiteSpace(reportedPath) ? null : PathTranslator.Translate(reportedPath, pathMappings);

    public async Task<IReadOnlyList<TitleCollection>> CollectionsAsync(string mediaType, int tmdbId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var collections = mediaType == "movie"
            ? db.Collections.Where(c => c.Movie!.TmdbId == tmdbId)
            : db.Collections.Where(c => c.Season!.Series!.TmdbId == tmdbId || c.Episode!.Season!.Series!.TmdbId == tmdbId);
        var rows = await collections.AsNoTracking()
            .Select(c => new
            {
                c.Id, c.Name, c.LocalPath,
                Season = c.EpisodeId != null ? (int?)c.Episode!.Season!.SeasonNumber : c.SeasonId != null ? c.Season!.SeasonNumber : null,
                Episode = c.EpisodeId != null ? (int?)c.Episode!.EpisodeNumber : null,
                Files = c.Files.OrderBy(f => f.Id).Select(f => new { f.Filename, f.Filesize }).ToList(),
            })
            .ToListAsync(ct);
        return rows
            .Select(r => new TitleCollection(r.Id, r.Name, r.LocalPath, r.Season, r.Episode,
                r.Files.Select(f => new TitleCollectionFile(f.Filename, f.Filesize)).ToList()))
            .ToList();
    }

    /// <summary>
    /// The relink of a title, written when <paramref name="apply"/>. Null when Jellyfin does not have
    /// the title. Throws when Jellyfin can't be reached.
    /// </summary>
    public async Task<RelinkPlan?> RelinkAsync(string mediaType, int tmdbId, bool apply, CancellationToken ct = default)
    {
        if (jellyfin is null) return null;
        var series = mediaType == "tv";
        var items = series ? await seriesDirectory.GetAsync(ct) : await movieDirectory.GetAsync(ct);
        var tmdbText = tmdbId.ToString(CultureInfo.InvariantCulture);
        if (items.FirstOrDefault(i => i.TmdbId == tmdbText) is not { } item) return null;

        var files = (await jellyfin.GetFilesAsync(item.Id, series, ct))
            .Select(f => f with { Path = Translate(f.Path) })
            .ToList();
        var plan = TitleRelink.Plan(series, await CollectionsAsync(mediaType, tmdbId, ct), files, _exists);
        if (!apply || plan.Changed.Count == 0) return plan;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var change in plan.Changed)
            await db.Collections.Where(c => c.Id == change.CollectionId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.LocalPath, change.NewPath), ct);
        await transaction.CommitAsync(ct);
        return plan with { Applied = true };
    }
}
