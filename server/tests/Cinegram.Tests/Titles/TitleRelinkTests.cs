using Xunit;
using Cinegram.Titles;

namespace Cinegram.Tests.Titles;

public class TitleRelinkTests
{
    private const string Dir = "/data/media/Series/Cyberpunk/Season 02";

    private static TitleCollection Episode(int id, int episode, string? localPath, params long[] sizes) =>
        new(id, $"C{id}", localPath, 2, episode, sizes.Select((s, i) => new TitleCollectionFile($"f{i}.mkv", s)).ToList());

    private static TitleFile Jellyfin(string name, long size, int episode) => new($"{Dir}/{name}", size, 2, episode);

    private static RelinkPlan Plan(IReadOnlyList<TitleCollection> collections, IReadOnlyList<TitleFile> files,
        params string[] onDisk) =>
        TitleRelink.Plan(true, collections, files, new HashSet<string>(onDisk.Select(n => $"{Dir}/{n}")).Contains);

    [Fact]
    public void A_missing_path_points_at_the_renamed_file_of_the_same_episode_and_size()
    {
        var plan = Plan(
            [Episode(1, 1, $"{Dir}/E01 [4K 4k].mkv", 300), Episode(2, 1, $"{Dir}/E01 [1080p].mkv", 100)],
            [Jellyfin("E01 [4K].mkv", 300, 1), Jellyfin("E01 [1080p].mkv", 100, 1), Jellyfin("E02 [4K].mkv", 300, 2)],
            "E01 [4K].mkv", "E01 [1080p].mkv", "E02 [4K].mkv");

        var change = Assert.Single(plan.Changed);
        Assert.Equal(new RelinkChange(1, "C1", 2, 1, $"{Dir}/E01 [4K 4k].mkv", $"{Dir}/E01 [4K].mkv"), change);
        Assert.Empty(plan.Unresolved);
        Assert.False(plan.Applied);
    }

    [Fact]
    public void A_collection_without_a_path_is_linked_when_its_file_is_found_and_left_quiet_when_not()
    {
        var plan = Plan([Episode(1, 1, null, 300), Episode(2, 2, null, 300)], [Jellyfin("E01.mkv", 300, 1)], "E01.mkv");

        Assert.Equal([1], plan.Changed.Select(c => c.CollectionId));
        Assert.Null(plan.Changed[0].OldPath);
        Assert.Empty(plan.Unresolved);
    }

    [Fact]
    public void A_multi_file_collection_is_skipped()
    {
        var plan = Plan([Episode(1, 1, $"{Dir}/gone.mkv", 200, 100), Episode(2, 2, null, 200, 100)],
            [Jellyfin("E01.mkv", 300, 1), Jellyfin("E02.mkv", 300, 2)], "E01.mkv", "E02.mkv");

        Assert.Empty(plan.Changed);
        var unresolved = Assert.Single(plan.Unresolved);
        Assert.Equal((1, TitleRelink.MultipleFiles), (unresolved.CollectionId, unresolved.Reason));
    }

    [Fact]
    public void Two_files_of_the_same_size_are_ambiguous_and_reported()
    {
        var plan = Plan([Episode(1, 1, $"{Dir}/gone.mkv", 300), Episode(2, 2, null, 500)],
            [Jellyfin("E01 a.mkv", 300, 1), Jellyfin("E01 b.mkv", 300, 1), Jellyfin("E02 a.mkv", 500, 2), Jellyfin("E02 b.mkv", 500, 2)],
            "E01 a.mkv", "E01 b.mkv", "E02 a.mkv", "E02 b.mkv");

        Assert.Empty(plan.Changed);
        Assert.Equal([(1, TitleRelink.Ambiguous), (2, TitleRelink.Ambiguous)],
            plan.Unresolved.Select(u => (u.CollectionId, u.Reason)));
    }

    [Fact]
    public void Two_collections_wanting_the_same_file_are_ambiguous()
    {
        var plan = Plan([Episode(1, 1, $"{Dir}/a.mkv", 300), Episode(2, 1, $"{Dir}/b.mkv", 300)],
            [Jellyfin("E01.mkv", 300, 1)], "E01.mkv");

        Assert.Empty(plan.Changed);
        Assert.Equal([TitleRelink.Ambiguous, TitleRelink.Ambiguous], plan.Unresolved.Select(u => u.Reason));
    }

    [Fact]
    public void A_file_another_collection_already_links_is_not_taken()
    {
        var plan = Plan([Episode(1, 1, $"{Dir}/gone.mkv", 300), Episode(2, 1, $"{Dir}/E01.mkv", 300)],
            [Jellyfin("E01.mkv", 300, 1)], "E01.mkv");

        Assert.Empty(plan.Changed);
        var unresolved = Assert.Single(plan.Unresolved);
        Assert.Equal((1, TitleRelink.AlreadyLinked), (unresolved.CollectionId, unresolved.Reason));
    }

    [Fact]
    public void A_missing_path_without_a_file_of_its_size_or_whose_candidate_is_not_on_disk_is_unresolved()
    {
        var plan = Plan([Episode(1, 1, $"{Dir}/gone.mkv", 300), Episode(2, 2, $"{Dir}/gone2.mkv", 400)],
            [Jellyfin("E01.mkv", 301, 1), Jellyfin("E02.mkv", 400, 2)], "E01.mkv");

        Assert.Empty(plan.Changed);
        Assert.Equal([TitleRelink.NoMatch, TitleRelink.NoMatch], plan.Unresolved.Select(u => u.Reason));
    }

    [Fact]
    public void A_series_only_looks_at_the_same_season_and_episode_but_a_movie_at_any_version()
    {
        var series = Plan([Episode(1, 1, $"{Dir}/gone.mkv", 300)], [Jellyfin("E02.mkv", 300, 2)], "E02.mkv");
        Assert.Empty(series.Changed);

        var movie = TitleRelink.Plan(false,
            [new TitleCollection(9, "Movie", "/movies/old name.mkv", null, null, [new TitleCollectionFile("m.mkv", 700)])],
            [new TitleFile("/movies/Movie - 1080p.mkv", 600, null, null), new TitleFile("/movies/Movie - 2160p.mkv", 700, null, null)],
            p => p.StartsWith("/movies/Movie", StringComparison.Ordinal));
        Assert.Equal("/movies/Movie - 2160p.mkv", Assert.Single(movie.Changed).NewPath);
    }

    [Fact]
    public void A_path_that_exists_is_left_alone()
    {
        var plan = Plan([Episode(1, 1, $"{Dir}/E01.mkv", 300)], [Jellyfin("E01 [4K].mkv", 300, 1)], "E01.mkv", "E01 [4K].mkv");

        Assert.Empty(plan.Changed);
        Assert.Empty(plan.Unresolved);
    }
}
