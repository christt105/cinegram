using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Library;
using Cinegram.Transfers;

namespace Cinegram.Versions;

/// <summary>
/// The versions of a series read from the catalogue, renaming them, and the download plan for a
/// chosen version per season. Only collections with files take part, as only those can download, and
/// a collection is on disk only when its local path is a file that exists.
/// </summary>
public class SeriesVersions(IDbContextFactory<CinegramDb> dbFactory)
{
    public async Task<IReadOnlyList<SeasonVersions>?> ListAsync(int seriesId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await LoadAsync(db, seriesId, ct);
    }

    /// <summary>
    /// Writes <paramref name="label"/> as the <c>notes</c> of every collection in the version, which
    /// makes it a version named by hand. An empty label clears them, back to the automatic grouping.
    /// </summary>
    public async Task<VersionResult<SeasonVersions>> RenameAsync(
        int seriesId, int seasonNumber, string key, string? label, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var seasons = await LoadAsync(db, seriesId, ct);
        if (seasons is null) return VersionResult<SeasonVersions>.Fail(VersionError.SeriesNotFound);
        var season = seasons.FirstOrDefault(s => s.Season == seasonNumber);
        if (season is null) return VersionResult<SeasonVersions>.Fail(VersionError.SeasonNotFound, seasonNumber);
        var version = season.Versions.FirstOrDefault(v => v.Key == key);
        if (version is null) return VersionResult<SeasonVersions>.Fail(VersionError.VersionNotFound, seasonNumber);

        var notes = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        var ids = version.CollectionIds.ToList();
        await db.Collections.Where(c => ids.Contains(c.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Notes, notes), ct);

        var updated = await LoadAsync(db, seriesId, ct);
        return new(updated!.First(s => s.Season == seasonNumber));
    }

    public async Task<VersionResult<SeriesDownloadPlan>> PlanAsync(
        int seriesId, VersionSelection selection, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var seasons = await LoadAsync(db, seriesId, ct);
        if (seasons is null) return VersionResult<SeriesDownloadPlan>.Fail(VersionError.SeriesNotFound);

        var requested = selection.Versions.Keys.ToList();
        if (selection.Season is { } only) requested.Add(only);
        foreach (var number in requested)
            if (seasons.All(s => s.Season != number))
                return VersionResult<SeriesDownloadPlan>.Fail(VersionError.SeasonNotFound, number);

        var queued = (await db.DownloadTasks
            .Where(t => TransferTasks.ActiveDownloadStatuses.Contains(t.Status))
            .Select(t => t.CollectionId)
            .ToListAsync(ct)).ToHashSet();

        var plans = new List<SeasonDownloadPlan>();
        foreach (var season in seasons.Where(s => selection.Season is null || s.Season == selection.Season))
        {
            SeriesVersion? chosen;
            if (selection.Versions.TryGetValue(season.Season, out var key))
            {
                chosen = season.Versions.FirstOrDefault(v => v.Key == key);
                if (chosen is null) return VersionResult<SeriesDownloadPlan>.Fail(VersionError.VersionNotFound, season.Season);
            }
            else
            {
                chosen = season.Versions.FirstOrDefault();
            }

            plans.Add(DownloadPlanner.Plan(season, chosen, selection.FillGaps, queued));
        }

        return new(DownloadPlanner.Combine(seriesId, selection.FillGaps, plans));
    }

    private static async Task<IReadOnlyList<SeasonVersions>?> LoadAsync(CinegramDb db, int seriesId, CancellationToken ct)
    {
        if (!await db.Series.AnyAsync(s => s.Id == seriesId, ct)) return null;

        var seasons = await db.Seasons.AsNoTracking()
            .Where(s => s.SeriesId == seriesId)
            .OrderBy(s => s.SeasonNumber).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.SeasonNumber, Episodes = s.Episodes.Select(e => e.EpisodeNumber).ToList() })
            .ToListAsync(ct);

        var episodeCollections = await db.Collections.AsNoTracking()
            .Where(c => c.EpisodeId != null && c.Episode!.Season!.SeriesId == seriesId && c.Files.Any())
            .Select(c => new
            {
                SeasonId = c.Episode!.SeasonId,
                Candidate = new VersionCandidate(c.Id, c.Episode.EpisodeNumber, c.Name, c.Quality, c.Codec,
                    c.AudioLanguages, c.SubtitleLanguages, c.Notes, c.LocalPath, c.Files.Sum(f => f.Filesize), false),
            })
            .ToListAsync(ct);
        var packs = await db.Collections.AsNoTracking()
            .Where(c => c.EpisodeId == null && c.SeasonId != null && c.Season!.SeriesId == seriesId && c.Files.Any())
            .Select(c => new
            {
                SeasonId = c.SeasonId!.Value,
                Candidate = new VersionCandidate(c.Id, null, c.Name, c.Quality, c.Codec,
                    c.AudioLanguages, c.SubtitleLanguages, c.Notes, c.LocalPath, c.Files.Sum(f => f.Filesize), false),
            })
            .ToListAsync(ct);
        var bySeason = episodeCollections.Concat(packs).ToLookup(c => c.SeasonId,
            c => c.Candidate.LocalPath is null ? c.Candidate : c.Candidate with { LocalExists = CatalogEndpoints.LocalExists(c.Candidate.LocalPath) });

        return seasons
            .GroupBy(s => s.SeasonNumber)
            .Select(g => VersionGrouping.Group(
                g.Key,
                g.SelectMany(s => s.Episodes),
                g.SelectMany(s => bySeason[s.Id])))
            .ToList();
    }
}
