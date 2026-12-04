using Xunit;
using Cinegram.Titles;

namespace Cinegram.Tests.Titles;

public class TitleFilePairingTests
{
    private const string Dir = "/data/media/Series/Cyberpunk/Season 02";

    private static TitleCollection Collection(int id, int? episode, string? localPath, params (string Name, long Size)[] files) =>
        new(id, $"C{id}", localPath, episode is null ? null : 2, episode, files.Select(f => new TitleCollectionFile(f.Name, f.Size)).ToList());

    private static JellyfinFileCheck File(string name, long? size, int? episode = 1, bool uploaded = false, bool sizeMatch = false,
        string? path = null) =>
        new(name, new TitleFile(path ?? $"{Dir}/{name}", size, episode is null ? null : 2, episode), uploaded, sizeMatch);

    [Fact]
    public void A_collection_whose_local_path_is_the_file_pairs_by_path_before_any_other_rule()
    {
        var collections = new[]
        {
            Collection(1, 1, null, ("S02E01 - [1080p].mkv", 100)),
            Collection(2, 1, $"{Dir}//S02E01 - [1080p].mkv/", ("S2 - 01.mkv", 100)),
        };

        var result = TitleFilePairing.Pair(true, [File("S02E01 - [1080p].mkv", 100, uploaded: true)], collections);

        Assert.Equal(new FilePairing(2, TitleFileMatch.Path), Assert.Single(result));
    }

    [Fact]
    public void The_same_name_and_size_pairs_by_name_preferring_the_same_episode()
    {
        var collections = new[]
        {
            Collection(1, 3, null, ("E.mkv", 100)),
            Collection(2, 1, null, ("E.mkv", 100)),
        };

        var result = TitleFilePairing.Pair(true, [File("E.mkv", 100, uploaded: true)], collections);

        Assert.Equal(new FilePairing(2, TitleFileMatch.Name), Assert.Single(result));
    }

    [Fact]
    public void A_split_upload_pairs_by_name_through_its_first_volume()
    {
        var collections = new[] { Collection(1, null, null, ("Movie (4).zip.001", 40), ("Movie (4).zip.002", 10)) };

        var result = TitleFilePairing.Pair(false, [File("Movie (4).mkv", 50, episode: null, uploaded: true)], collections);

        Assert.Equal(new FilePairing(1, TitleFileMatch.Name), Assert.Single(result));
    }

    [Fact]
    public void A_single_file_collection_of_the_same_episode_and_exact_size_pairs_by_size_episode()
    {
        var collections = new[]
        {
            Collection(1, 2, null, ("S2 - 02 [4K].mkv", 300)),
            Collection(2, 1, null, ("S2 - 01 [4K].mkv", 300)),
            Collection(3, 1, null, ("S2 - 01 [4K].zip.001", 200), ("S2 - 01 [4K].zip.002", 100)),
        };

        var result = TitleFilePairing.Pair(true, [File("S02E01 - [4K].mkv", 300, sizeMatch: true)], collections);

        Assert.Equal(new FilePairing(2, TitleFileMatch.SizeEpisode), Assert.Single(result));
    }

    [Fact]
    public void A_movie_pairs_by_size_with_any_of_its_single_file_collections()
    {
        var collections = new[] { Collection(7, null, null, ("Other name.mkv", 500)) };

        var result = TitleFilePairing.Pair(false, [File("Movie - 2160p.mkv", 500, episode: null, sizeMatch: true)], collections);

        Assert.Equal(new FilePairing(7, TitleFileMatch.SizeEpisode), Assert.Single(result));
    }

    [Fact]
    public void The_same_size_in_another_episode_is_only_reported_as_size_title()
    {
        var collections = new[] { Collection(1, 2, null, ("S2 - 02.mkv", 100)) };

        var result = TitleFilePairing.Pair(true,
            [File("S02E01.mkv", 100, sizeMatch: true), File("S02E03.mkv", 999), File("S02E04.mkv", null)], collections);

        Assert.Equal([new FilePairing(null, TitleFileMatch.SizeTitle), new FilePairing(null, null), new FilePairing(null, null)], result);
    }

    [Fact]
    public void A_collection_pairs_with_one_file_only_and_a_stronger_rule_on_a_later_file_wins()
    {
        var collections = new[] { Collection(1, 1, $"{Dir}/b.mkv", ("x.mkv", 100)) };

        var result = TitleFilePairing.Pair(true, [File("a.mkv", 100), File("b.mkv", 100)], collections);

        Assert.Equal([new FilePairing(null, null), new FilePairing(1, TitleFileMatch.Path)], result);
    }

    [Fact]
    public void An_uploaded_file_whose_collections_are_all_taken_keeps_the_name_match_without_a_collection()
    {
        var collections = new[] { Collection(1, 1, null, ("E.mkv", 100)) };

        var result = TitleFilePairing.Pair(true,
            [File("E.mkv", 100, uploaded: true, path: "/a/E.mkv"), File("E.mkv", 100, uploaded: true, path: "/b/E.mkv")], collections);

        Assert.Equal([new FilePairing(1, TitleFileMatch.Name), new FilePairing(null, TitleFileMatch.Name)], result);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("/data//media/a.mkv", "/data/media/a.mkv")]
    [InlineData("C:\\media\\a.mkv", "C:/media/a.mkv")]
    [InlineData("/data/media/", "/data/media")]
    [InlineData("/data/Cari\u006E\u0303o.mkv", "/data/Cari\u00F1o.mkv")]
    public void Paths_are_compared_normalized(string? path, string? expected) =>
        Assert.Equal(expected, TitleFilePairing.NormalizePath(path));
}
