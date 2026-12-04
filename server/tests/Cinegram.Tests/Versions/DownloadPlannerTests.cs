using Xunit;
using Cinegram.Versions;

namespace Cinegram.Tests.Versions;

public class DownloadPlannerTests
{
    private static int _nextId = 1;

    private static VersionCandidate Episode(int episode, string quality, string? localPath = null, string? name = null,
        int? id = null, bool exists = true) =>
        new(id ?? _nextId++, episode, name ?? $"E{episode:00} {quality}", quality, null, null, null, null, localPath, 10,
            localPath is not null && exists);

    private static IEnumerable<int> Range(int count) => Enumerable.Range(1, count);

    /// <summary>A 1080p version with all ten episodes and a 4K one missing E07 and E09.</summary>
    private static SeasonVersions PartialFourK() =>
        VersionGrouping.Group(2, Range(10),
            Range(10).Select(e => Episode(e, "1080p"))
                .Concat(Range(10).Where(e => e is not 7 and not 9).Select(e => Episode(e, "4K"))));

    private static SeriesVersion Version(SeasonVersions season, string quality) =>
        season.Versions.Single(v => v.Quality == quality);

    [Fact]
    public void Plan_TakesTheChosenVersion()
    {
        var season = VersionGrouping.Group(2, Range(10),
            Range(10).Select(e => Episode(e, "1080p")).Concat(Range(10).Select(e => Episode(e, "4K"))));
        var fourK = Version(season, "4K");

        var plan = DownloadPlanner.Plan(season, fourK, fillGaps: true, new HashSet<int>());

        Assert.Equal(fourK.CollectionIds, plan.Collections.Select(c => c.Id));
        Assert.Equal(100, plan.SizeBytes);
        Assert.Empty(plan.FilledGaps);
        Assert.Empty(plan.SkippedGaps);
        Assert.Equal(fourK.Key, plan.VersionKey);
    }

    [Fact]
    public void Plan_FillsGapsFromTheNextVersion()
    {
        var season = PartialFourK();
        var hd = Version(season, "1080p");

        var plan = DownloadPlanner.Plan(season, Version(season, "4K"), fillGaps: true, new HashSet<int>());

        Assert.Equal(10, plan.Collections.Count);
        Assert.Equal([7, 9], plan.FilledGaps.Select(g => g.Episode));
        Assert.All(plan.FilledGaps, g => Assert.Equal(hd.Key, g.VersionKey));
        Assert.Equal(hd.Key, plan.Collections.Single(c => c.EpisodeNumber == 7).VersionKey);
        Assert.Empty(plan.SkippedGaps);
    }

    [Fact]
    public void Plan_SkipsGapsWhenAskedTo()
    {
        var season = PartialFourK();

        var plan = DownloadPlanner.Plan(season, Version(season, "4K"), fillGaps: false, new HashSet<int>());

        Assert.Equal(8, plan.Collections.Count);
        Assert.Equal([7, 9], plan.SkippedGaps);
        Assert.Empty(plan.FilledGaps);
    }

    [Fact]
    public void Plan_FillsEachGapFromTheFirstVersionInDefaultOrderThatHasIt()
    {
        var season = VersionGrouping.Group(1, Range(4),
            [
                Episode(1, "480p"), Episode(2, "480p"), Episode(3, "480p"),
                Episode(1, "1080p"), Episode(2, "1080p"), Episode(4, "1080p"),
                Episode(1, "720p"), Episode(3, "720p"), Episode(4, "720p"),
                Episode(1, "4K"),
            ]);

        var plan = DownloadPlanner.Plan(season, Version(season, "4K"), fillGaps: true, new HashSet<int>());

        var quality = season.Versions.ToDictionary(v => v.Key, v => v.Quality);
        Assert.Equal([2, 3, 4], plan.FilledGaps.Select(g => g.Episode));
        Assert.Equal(["1080p", "720p", "1080p"], plan.FilledGaps.Select(g => quality[g.VersionKey]));
    }

    [Fact]
    public void Plan_LeavesOutDuplicatesButKeepsParts()
    {
        var season = VersionGrouping.Group(1, Range(2),
            [
                Episode(1, "1080p", name: "Pilot", id: 501),
                Episode(1, "1080p", name: "Pilot", id: 502),
                Episode(2, "1080p", name: "Two (Part 1)", id: 503),
                Episode(2, "1080p", name: "Two (Part 2)", id: 504),
            ]);

        var plan = DownloadPlanner.Plan(season, season.Versions[0], fillGaps: true, new HashSet<int>());

        Assert.Equal([502, 503, 504], plan.Collections.Select(c => c.Id));
        Assert.Equal(1, plan.DuplicatesSkipped);
    }

    [Fact]
    public void Plan_ReportsCollectionsOnDiskOrQueuedInsteadOfPlanningThem()
    {
        var season = VersionGrouping.Group(1, Range(3),
            [Episode(1, "1080p", "/media/e1.mkv", id: 601), Episode(2, "1080p", id: 602), Episode(3, "1080p", id: 603)]);

        var plan = DownloadPlanner.Plan(season, season.Versions[0], fillGaps: true, new HashSet<int> { 602 });

        Assert.Equal([603], plan.Collections.Select(c => c.Id));
        Assert.Equal([601], plan.AlreadyOnDisk);
        Assert.Equal([602], plan.AlreadyQueued);
        Assert.Equal(10, plan.SizeBytes);
    }

    [Fact]
    public void Plan_DownloadsACollectionWhoseLocalPathIsMissingOnDisk()
    {
        var season = VersionGrouping.Group(1, Range(2),
            [Episode(1, "1080p", "/media/renamed.mkv", id: 611, exists: false), Episode(2, "1080p", "/media/e2.mkv", id: 612)]);

        var plan = DownloadPlanner.Plan(season, season.Versions[0], fillGaps: true, new HashSet<int>());

        Assert.Equal([611], plan.Collections.Select(c => c.Id));
        Assert.Equal([612], plan.AlreadyOnDisk);
    }

    [Fact]
    public void Plan_NeitherFillsFromPacksNorHasGapsWhenAPackIsChosen()
    {
        var pack = new VersionCandidate(700, null, "Pack", "4K", null, null, null, null, null, 5000);
        var season = VersionGrouping.Group(1, Range(2), [pack, Episode(1, "1080p")]);
        var episodes = season.Versions.Single(v => !v.IsPack);

        var fromEpisodes = DownloadPlanner.Plan(season, episodes, fillGaps: true, new HashSet<int>());
        var fromPack = DownloadPlanner.Plan(season, season.Versions.Single(v => v.IsPack), fillGaps: false, new HashSet<int>());

        Assert.Empty(fromEpisodes.FilledGaps);
        Assert.Empty(fromEpisodes.SkippedGaps);
        Assert.Equal([700], fromPack.Collections.Select(c => c.Id));
        Assert.Empty(fromPack.SkippedGaps);
    }

    [Fact]
    public void Plan_IsEmptyForASeasonWithoutVersions()
    {
        var plan = DownloadPlanner.Plan(VersionGrouping.Group(1, Range(2), []), null, fillGaps: true, new HashSet<int>());

        Assert.Empty(plan.Collections);
        Assert.Null(plan.VersionKey);
    }

    [Fact]
    public void Combine_AddsUpTheSeasons()
    {
        var season = PartialFourK();
        var plans = new[]
        {
            DownloadPlanner.Plan(season, Version(season, "4K"), fillGaps: false, new HashSet<int>()),
            DownloadPlanner.Plan(season, Version(season, "1080p"), fillGaps: false, new HashSet<int>()),
        };

        var total = DownloadPlanner.Combine(5, false, plans);

        Assert.Equal(18, total.CollectionCount);
        Assert.Equal(180, total.SizeBytes);
        Assert.Equal(5, total.SeriesId);
    }
}
