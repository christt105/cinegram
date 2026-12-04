using Xunit;
using Cinegram.Versions;

namespace Cinegram.Tests.Versions;

public class VersionGroupingTests
{
    private static int _nextId = 1;

    private static VersionCandidate Episode(int episode, string? quality = "1080p", string? codec = "H.264/AVC",
        string? audio = null, string? subs = null, string? notes = null, string? name = null, long size = 100,
        string? localPath = null, int? id = null, bool exists = true) =>
        new(id ?? _nextId++, episode, name ?? $"E{episode:00}", quality, codec, audio, subs, notes, localPath, size,
            localPath is not null && exists);

    private static VersionCandidate Pack(string? quality = "1080p", string? notes = null, int? id = null) =>
        new(id ?? _nextId++, null, "Season pack", quality, "H.264/AVC", null, null, notes, null, 1000);

    private static IEnumerable<int> Range(int count) => Enumerable.Range(1, count);

    [Fact]
    public void Group_SplitsTwoVersionsByTechnicalTuple()
    {
        var candidates = Range(10).Select(e => Episode(e))
            .Concat(Range(10).Select(e => Episode(e, "4K HDR", "H.265/HEVC", name: $"E{e:00} [4K]", size: 300)));

        var season = VersionGrouping.Group(2, Range(10), candidates);

        Assert.Equal(2, season.Versions.Count);
        Assert.All(season.Versions, v => Assert.Equal(Range(10), v.Episodes));
        Assert.Equal("4K HDR · H.265/HEVC", season.Versions[0].Label);
        Assert.Equal("1080p · H.264/AVC", season.Versions[1].Label);
        Assert.Equal(3000, season.Versions[0].SizeBytes);
        Assert.All(season.Versions, v => Assert.Equal(SeriesVersion.EpisodesKind, v.Kind));
        Assert.All(season.Versions, v => Assert.False(v.Manual));
    }

    [Fact]
    public void Group_TellsVersionsApartByLanguagesAndNamesAnUnknownQuality()
    {
        var candidates = Range(26).Select(e => Episode(e, "1080p", null, "jpn,cat,eng", "spa,eng"))
            .Concat(Range(26).Select(e => Episode(e, null, null, "spa", "")));

        var season = VersionGrouping.Group(2, Range(26), candidates);

        Assert.Equal(2, season.Versions.Count);
        Assert.Equal("1080p", season.Versions[0].Label);
        Assert.Equal("cat,eng,jpn", season.Versions[0].AudioLanguages);
        Assert.Equal("eng,spa", season.Versions[0].SubtitleLanguages);
        Assert.Equal(VersionGrouping.UnknownQuality, season.Versions[1].Label);
        Assert.Null(season.Versions[1].SubtitleLanguages);
    }

    [Fact]
    public void Group_AddsAudioToLabelsOnlyWhenTheyClash()
    {
        var candidates = new[]
        {
            Episode(1, audio: "spa"), Episode(2, audio: "spa"),
            Episode(1, audio: "jpn"),
            Episode(1, "720p"),
        };

        var labels = VersionGrouping.Group(1, Range(2), candidates).Versions.Select(v => v.Label).ToList();

        Assert.Equal(["1080p · H.264/AVC · spa", "1080p · H.264/AVC · jpn", "720p · H.264/AVC"], labels);
    }

    [Fact]
    public void Key_NormalizesCaseSpacesAndLanguageOrder()
    {
        var a = Episode(1, " 1080P ", "h.264/avc", "eng, SPA", "spa,eng");
        var b = Episode(1, "1080p", "H.264/AVC", "spa,eng", " eng,spa ");

        Assert.Equal(VersionGrouping.Key(a), VersionGrouping.Key(b));
        Assert.Equal("auto|1080p|h.264/avc|eng,spa|eng,spa", VersionGrouping.Key(a));
    }

    [Fact]
    public void Group_KeysCollectionsWithNotesByTheirNotes()
    {
        var candidates = new[]
        {
            Episode(1, "1080p", notes: "Remastered"),
            Episode(2, "720p", notes: " Remastered "),
            Episode(1, "1080p"),
        };

        var season = VersionGrouping.Group(1, Range(2), candidates);

        var manual = season.Versions[0];
        Assert.Equal("notes:Remastered", manual.Key);
        Assert.Equal("Remastered", manual.Label);
        Assert.True(manual.Manual);
        Assert.Equal([1, 2], manual.Episodes);
        Assert.False(season.Versions[1].Manual);
    }

    [Fact]
    public void Group_MakesEachSeasonPackItsOwnVersion()
    {
        var first = Pack(id: 9001);
        var second = Pack(id: 9002);
        var candidates = new[] { first, second, Episode(1), Episode(2) };

        var season = VersionGrouping.Group(1, Range(3), candidates);

        var packs = season.Versions.Where(v => v.Kind == SeriesVersion.PackKind).ToList();
        Assert.Equal(["pack:9001", "pack:9002"], packs.Select(p => p.Key));
        Assert.All(packs, p => Assert.Equal(Range(3), p.Episodes));
        Assert.Equal("Season pack · 1080p · H.264/AVC", packs[0].Label);
        Assert.Equal("pack:9003", VersionGrouping.Key(Pack(notes: "Named", id: 9003)));
    }

    [Fact]
    public void Group_KeepsOnlyTheNewestOfSameNamedDuplicates()
    {
        var older = Range(14).Select(e => Episode(e, "1080p", "H.265/HEVC", name: $"Firefly S01E{e:00}", id: 2982 + e)).ToList();
        var newer = Range(14).Select(e => Episode(e, "1080p", "H.265/HEVC", name: $"Firefly S01E{e:00}", id: 2996 + e)).ToList();

        var version = Assert.Single(VersionGrouping.Group(1, Range(14), older.Concat(newer)).Versions);

        Assert.Equal(14, version.DuplicateCount);
        Assert.Equal(older.Select(c => c.Id), version.DuplicateIds);
        Assert.Equal(newer.Sum(c => c.SizeBytes), version.SizeBytes);
        Assert.Equal(28, version.CollectionIds.Count);
    }

    [Fact]
    public void Group_KeepsDifferentlyNamedCollectionsOfAnEpisodeAsParts()
    {
        var candidates = new[]
        {
            Episode(1, null, null, name: "The Office - S04E01 - Fun Run"),
            Episode(2, null, null, name: "The Office - S04E02 - Dunder Mifflin Infinity (Parte 1)"),
            Episode(2, null, null, name: "The Office - S04E02 - Dunder Mifflin Infinity (Parte 2)"),
        };

        var version = Assert.Single(VersionGrouping.Group(4, Range(2), candidates).Versions);

        Assert.Equal(0, version.DuplicateCount);
        Assert.Equal(2, version.Downloads(2).Count());
        Assert.Equal(300, version.SizeBytes);
    }

    [Fact]
    public void Group_TreatsNamesThatDifferOnlyInCaseAsDuplicates()
    {
        var candidates = new[] { Episode(1, name: "Pilot"), Episode(1, name: " pilot ") };

        Assert.Equal(1, Assert.Single(VersionGrouping.Group(1, Range(1), candidates).Versions).DuplicateCount);
    }

    [Fact]
    public void Group_OrdersByEpisodeCountThenResolution()
    {
        var candidates = Range(3).Select(e => Episode(e, "720p"))
            .Concat(Range(2).Select(e => Episode(e, "4K")))
            .Concat(Range(3).Select(e => Episode(e, "1080p")))
            .Concat(Range(3).Select(e => Episode(e, "")));

        var qualities = VersionGrouping.Group(1, Range(3), candidates).Versions.Select(v => v.Quality).ToList();

        Assert.Equal(["1080p", "720p", null, "4K"], qualities);
    }

    [Theory]
    [InlineData("4K HDR", 2160)]
    [InlineData("2160p", 2160)]
    [InlineData("1080p", 1080)]
    [InlineData("720p", 720)]
    [InlineData("480p", 480)]
    [InlineData(null, 0)]
    [InlineData("WEB-DL", 0)]
    public void ResolutionRank_RanksKnownResolutions(string? quality, int rank) =>
        Assert.Equal(rank, VersionGrouping.ResolutionRank(quality));

    [Fact]
    public void Group_TreatsSpecialsAsAnyOtherSeason()
    {
        var season = VersionGrouping.Group(0, Range(2), [Episode(1), Episode(2)]);

        Assert.Equal(0, season.Season);
        Assert.Equal([1, 2], Assert.Single(season.Versions).Episodes);
    }

    [Fact]
    public void Group_ReportsWhichCollectionsAreOnDisk()
    {
        var version = Assert.Single(VersionGrouping.Group(1, Range(3),
            [Episode(1, localPath: "/data/media/a.mkv"), Episode(2), Episode(3, localPath: "/data/media/gone.mkv", exists: false)]).Versions);

        Assert.Equal([true, false, false], version.Collections.Select(c => c.OnDisk));
        Assert.Equal([false, false, true], version.Collections.Select(c => c.LocalMissing));
    }
}
