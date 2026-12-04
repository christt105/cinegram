namespace Cinegram.Versions;

/// <summary>
/// Picks the collections that download a season with a chosen version. Episodes the version lacks
/// but another one has are gaps: with <c>fillGaps</c> each comes from the first version after it in
/// default order that has it, otherwise it is skipped. Season packs never fill gaps, and choosing a
/// pack has none. Duplicates are left out; collections already on disk or already queued are
/// reported instead of planned. Pure, so it is tested without a database.
/// </summary>
public static class DownloadPlanner
{
    public static SeasonDownloadPlan Plan(SeasonVersions season, SeriesVersion? chosen, bool fillGaps, IReadOnlySet<int> queued)
    {
        if (chosen is null)
            return new SeasonDownloadPlan(season.Season, null, null, [], 0, [], [], [], [], 0);

        var picked = chosen.Collections.Where(c => !c.Duplicate)
            .Select(c => (Collection: c, Version: chosen))
            .ToList();
        var filled = new List<FilledGap>();
        var skipped = new List<int>();

        if (!chosen.IsPack)
        {
            var others = season.Versions.Where(v => v.Key != chosen.Key && !v.IsPack).ToList();
            var gaps = others.SelectMany(v => v.Episodes).Except(chosen.Episodes).Distinct().Order();
            foreach (var episode in gaps)
            {
                if (!fillGaps)
                {
                    skipped.Add(episode);
                    continue;
                }

                var source = others.First(v => v.Episodes.Contains(episode));
                filled.Add(new FilledGap(episode, source.Key, source.Label));
                picked.AddRange(source.Downloads(episode).Select(c => (c, source)));
            }
        }

        var ordered = picked.OrderBy(p => p.Collection.EpisodeNumber).ThenBy(p => p.Collection.Id).ToList();
        var onDisk = ordered.Where(p => p.Collection.OnDisk).Select(p => p.Collection.Id).ToList();
        var alreadyQueued = ordered.Where(p => !p.Collection.OnDisk && queued.Contains(p.Collection.Id))
            .Select(p => p.Collection.Id).ToList();
        var planned = ordered
            .Where(p => !p.Collection.OnDisk && !queued.Contains(p.Collection.Id))
            .Select(p => new PlannedCollection(p.Collection.Id, p.Collection.EpisodeNumber, p.Collection.Name,
                p.Collection.SizeBytes, p.Version.Key))
            .ToList();

        return new SeasonDownloadPlan(
            season.Season, chosen.Key, chosen.Label, planned, planned.Sum(c => c.SizeBytes), onDisk, alreadyQueued,
            filled, skipped, chosen.DuplicateCount);
    }

    public static SeriesDownloadPlan Combine(int seriesId, bool fillGaps, IReadOnlyList<SeasonDownloadPlan> seasons) =>
        new(seriesId, fillGaps, seasons,
            seasons.Sum(s => s.Collections.Count),
            seasons.Sum(s => s.SizeBytes),
            seasons.Sum(s => s.AlreadyOnDisk.Count),
            seasons.Sum(s => s.AlreadyQueued.Count));
}
