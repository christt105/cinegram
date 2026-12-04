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
    public void A_collection_without_a_path_is_never_linked_and_only_reported_when_a_free_file_of_its_size_exists()
    {
        var plan = Plan([Episode(1, 1, null, 300), Episode(2, 2, null, 300), Episode(3, 3, null, 500), Episode(4, 3, $"{Dir}/E03.mkv", 500)],
            [Jellyfin("E01.mkv", 300, 1), Jellyfin("E03.mkv", 500, 3)], "E01.mkv", "E03.mkv");

        Assert.Empty(plan.Changed);
        var unresolved = Assert.Single(plan.Unresolved);
        Assert.Equal((1, TitleRelink.NeverLinked), (unresolved.CollectionId, unresolved.Reason));
    }

    [Fact]
    public void Movie_copies_uploaded_from_the_library_are_reported_and_never_linked_to_their_originals()
    {
        const string movieDir = "/data/media/Peliculas/Cariño, Cuánto Te Odio (2021) [tmdbid-603661]";
        TitleCollection Uploaded(int id, string name, params (string File, long Size)[] files) =>
            new(id, name, null, null, null, files.Select(f => new TitleCollectionFile(f.File, f.Size)).ToList());
        var originals = new[]
        {
            new TitleFile($"{movieDir}/Cariño, Cuánto Te Odio (2021).mkv", 2168455779, null, null),
            new TitleFile($"{movieDir}/Cariño, Cuánto Te Odio (2021) (2).mkv", 2126524034, null, null),
            new TitleFile($"{movieDir}/Cariño, Cuánto Te Odio (2021) (3).mkv", 2986678802, null, null),
            new TitleFile($"{movieDir}/Cariño, Cuánto Te Odio (2021) (4).mkv", 4834402905, null, null),
            new TitleFile($"{movieDir}/Cariño, Cuánto Te Odio (2021) (5).mkv", 3203297092, null, null),
        };

        var plan = TitleRelink.Plan(false,
            [
                Uploaded(3311, "Cariño, Cuánto Te Odio (2021)", ("Cariño, Cuánto Te Odio (2021).mkv", 2168455779)),
                Uploaded(3312, "Cariño, Cuánto Te Odio (2021) (2)", ("Cariño, Cuánto Te Odio (2021) (2).mkv", 2126524034)),
                Uploaded(3313, "Cariño, Cuánto Te Odio (2021) (4)",
                    ("Cariño, Cuánto Te Odio (2021) (4).zip.001", 4089446400), ("Cariño, Cuánto Te Odio (2021) (4).zip.002", 744956505)),
                Uploaded(3314, "Cariño, Cuánto Te Odio (2021) (3)", ("Cariño, Cuánto Te Odio (2021) (3).mkv", 2986678802)),
                Uploaded(3315, "Cariño, Cuánto Te Odio (2021) (5)", ("Cariño, Cuánto Te Odio (2021) (5).mkv", 3203297092)),
                Uploaded(3316, "Cariño, Cuánto Te Odio (2021) (5)", ("Cariño, Cuánto Te Odio (2021) (5).mkv", 3203297092)),
            ],
            originals, _ => true);

        Assert.Empty(plan.Changed);
        Assert.Equal([3311, 3312, 3314, 3315, 3316], plan.Unresolved.Select(u => u.CollectionId));
        Assert.All(plan.Unresolved, u => Assert.Equal(TitleRelink.NeverLinked, u.Reason));
    }

    [Fact]
    public void Downloaded_episodes_whose_files_were_renamed_are_still_relinked()
    {
        const string season = "/data/media/70-79_Media/Series/Cyberpunk Edgerunners [tvdbid-384541]/Season 02";
        TitleCollection Downloaded(int id, int episode, string tag, long size) =>
            new(id, $"Cyberpunk Edgerunners S2 - {episode:D2}", $"{season}/Cyberpunk Edgerunners S02E{episode:D2} - {tag}.mkv",
                2, episode, [new TitleCollectionFile($"S2E{episode:D2}.mkv", size)]);
        var renamed = new[]
        {
            new TitleFile($"{season}/Cyberpunk Edgerunners S02E01 - [1080p].mkv", 1_500_000_000, 2, 1),
            new TitleFile($"{season}/Cyberpunk Edgerunners S02E01 - [4K].mkv", 6_000_000_000, 2, 1),
            new TitleFile($"{season}/Cyberpunk Edgerunners S02E02 - [1080p].mkv", 1_400_000_000, 2, 2),
        };

        var plan = TitleRelink.Plan(true,
            [Downloaded(3371, 1, "1080p", 1_500_000_000), Downloaded(3382, 1, "4K 4k", 6_000_000_000), Downloaded(3372, 2, "1080p", 1_400_000_000)],
            renamed, renamed.Select(f => f.Path!).ToHashSet().Contains);

        Assert.Equal([(3371, $"{season}/Cyberpunk Edgerunners S02E01 - [1080p].mkv"), (3382, $"{season}/Cyberpunk Edgerunners S02E01 - [4K].mkv"),
                (3372, $"{season}/Cyberpunk Edgerunners S02E02 - [1080p].mkv")],
            plan.Changed.Select(c => (c.CollectionId, c.NewPath)));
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
        var plan = Plan([Episode(1, 1, $"{Dir}/gone.mkv", 300), Episode(2, 2, $"{Dir}/gone2.mkv", 500)],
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
