using Cinegram.MediaFiles;
using Cinegram.Transfers;
using Xunit;

namespace Cinegram.Tests.Transfers;

public class DownloadPlacementPlannerTests
{
    private static readonly LibraryPaths Library = new("/lib/movies", "/lib/shows", "/lib/downloads");

    private static DownloadJob SeasonPack(int season, string? suffix = null) => new()
    {
        TaskId = 1,
        CollectionId = 1,
        MediaType = "tv",
        Title = "Historias Corrientes",
        TmdbId = 31132,
        SeasonNumber = season,
        Quality = "1080p",
        NameSuffix = suffix,
        Files = [],
    };

    private static IReadOnlyList<VideoPlacement> Plan(DownloadJob task, params string[] names) =>
        DownloadPlacementPlanner.Plan(task, names.Select(n => "/tmp/x/extracted/" + n).ToList(), Library, null, _ => false);

    [Fact]
    public void Each_video_of_a_season_pack_goes_to_the_episode_its_name_says()
    {
        var placed = Plan(SeasonPack(2, "Latino"),
            "Regular.Show.S02E03.1080p.WEB-DL.x264-GRP.mkv",
            "Historias Corrientes 2x01.mkv",
            "Historias_Corrientes_S02E02_(1080p).mp4");

        Assert.Equal(
            [
                "/lib/shows/Historias Corrientes [tmdbid-31132]/Season 02/Historias Corrientes S02E01 - [1080p Latino].mkv",
                "/lib/shows/Historias Corrientes [tmdbid-31132]/Season 02/Historias Corrientes S02E02 - [1080p Latino].mp4",
                "/lib/shows/Historias Corrientes [tmdbid-31132]/Season 02/Historias Corrientes S02E03 - [1080p Latino].mkv",
            ],
            placed.Select(p => p.Destination));
        Assert.Equal([1, 2, 3], placed.Select(p => p.EpisodeNumber));
    }

    [Fact]
    public void A_single_episode_in_a_season_collection_keeps_its_own_number()
    {
        var placed = Plan(SeasonPack(1), "Doraemon_#01x27_¡Aquí_Llega_El_Escuadrón_Intensificador_De_Emociones!.mp4");

        var only = Assert.Single(placed);
        Assert.Equal(27, only.EpisodeNumber);
        Assert.EndsWith("Season 01/Historias Corrientes S01E27 - [1080p].mp4", only.Destination);
    }

    [Fact]
    public void A_video_without_an_episode_number_refuses_the_whole_pack()
    {
        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(2), "Show S02E01.mkv", "Making of.mkv"));

        Assert.Contains("season 2 pack", error.Message);
        Assert.Contains("no episode number in Making of.mkv", error.Message);
        Assert.Contains("Nothing was moved", error.Message);
    }

    [Fact]
    public void Episode_zero_counts_as_no_episode_number()
    {
        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(1), "Show S01E00.mkv"));

        Assert.Contains("no episode number in Show S01E00.mkv", error.Message);
    }

    [Fact]
    public void A_video_of_another_season_refuses_the_whole_pack()
    {
        var error = Assert.Throws<Exception>(() =>
            Plan(SeasonPack(1), "Doraemon_#01x02_x.mp4", "Doraemon_#02x74_Crónica_De_Un_Día_A_La_Deriva_En_El_Pasado.mp4"));

        Assert.Contains("another season in Doraemon_#02x74_Crónica_De_Un_Día_A_La_Deriva_En_El_Pasado.mp4 (season 2)", error.Message);
    }

    [Fact]
    public void Two_videos_of_the_same_episode_refuse_the_pack()
    {
        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(1), "Show S01E04.mkv", "Show 1x04 sample.mkv"));

        Assert.Contains("more than one video for episode 4 (Show 1x04 sample.mkv, Show S01E04.mkv)", error.Message);
    }

    [Fact]
    public void An_episode_taken_by_another_collection_gets_a_numbered_variant()
    {
        var taken = "/lib/shows/Historias Corrientes [tmdbid-31132]/Season 02/Historias Corrientes S02E01 - [1080p].mkv";

        var placed = DownloadPlacementPlanner.Plan(
            SeasonPack(2), ["/tmp/x/Show S02E01.mkv"], Library, null, path => path == taken);

        Assert.Equal(
            "/lib/shows/Historias Corrientes [tmdbid-31132]/Season 02/Historias Corrientes S02E01 - [1080p] (2).mkv",
            Assert.Single(placed).Destination);
    }

    [Fact]
    public void Plain_leading_numbers_from_one_to_the_count_number_a_pack_without_markers()
    {
        var placed = Plan(SeasonPack(1), "03 - Cruel mar.avi", "01 - Nueva sangre.avi", "2. Tiempo de titanes.avi");

        Assert.Equal([1, 2, 3], placed.Select(p => p.EpisodeNumber));
        Assert.EndsWith("Historias Corrientes S01E01 - [1080p].avi", placed[0].Destination);
        Assert.Contains("01 - Nueva sangre.avi", placed[0].Source);
    }

    [Fact]
    public void Leading_numbers_with_a_gap_are_not_trusted()
    {
        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(1), "01 - Nueva sangre.avi", "03 - Cruel mar.avi"));

        Assert.Contains("no episode number in 01 - Nueva sangre.avi, 03 - Cruel mar.avi", error.Message);
    }

    [Fact]
    public void Leading_numbers_are_not_trusted_when_another_video_has_a_marker()
    {
        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(1), "1 - Nueva sangre.avi", "Show S01E02.avi"));

        Assert.Contains("no episode number in 1 - Nueva sangre.avi", error.Message);
    }

    [Fact]
    public void A_pack_of_bare_titles_fails_listing_every_name()
    {
        string[] names =
        [
            "Nueva sangre.avi", "Tiempo de titanes.avi", "Cruel mar.avi",
            "Gigantes de los cielos.avi", "Espiritus del bosque helado.avi", "La muerte de una dinastia.avi",
        ];

        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(1), names));

        Assert.All(names, name => Assert.Contains(name, error.Message));
        Assert.DoesNotContain("more)", error.Message);
    }

    [Fact]
    public void A_year_or_a_resolution_at_the_start_is_not_a_leading_number()
    {
        var error = Assert.Throws<Exception>(() => Plan(SeasonPack(1), "1999 Nueva sangre.avi"));

        Assert.Contains("no episode number", error.Message);
    }

    [Theory]
    [InlineData("1080p/HDR")]
    [InlineData("1080p/../../../x")]
    [InlineData("..")]
    [InlineData("1080p\0")]
    public void A_quality_with_separators_or_dots_stays_in_the_season_folder(string quality)
    {
        var task = SeasonPack(1);
        task.Quality = quality;

        var placed = Plan(task, "Historias Corrientes S01E01.mkv");

        var destination = Assert.Single(placed).Destination;
        Assert.Equal("/lib/shows/Historias Corrientes [tmdbid-31132]/Season 01", Path.GetDirectoryName(destination));
        Assert.StartsWith("Historias Corrientes S01E01", Path.GetFileName(destination));
    }

    [Fact]
    public void A_title_made_of_dots_and_separators_stays_in_the_library()
    {
        var task = SeasonPack(1);
        task.Title = "../../..";

        var placed = Plan(task, "S01E01.mkv");

        Assert.StartsWith("/lib/shows/", Assert.Single(placed).Destination);
        Assert.DoesNotContain("..", Assert.Single(placed).Destination);
    }
}
