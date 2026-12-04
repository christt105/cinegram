using Xunit;
using Cinegram.Data;
using Cinegram.Jellyfin;
using Cinegram.Library;

namespace Cinegram.Tests.Library;

public class SeriesCoverageRulesTests
{
    private const string ShowId = "jf-show";
    private const int TmdbId = 1429;

    private static JellyfinItem Show(string id = ShowId, string name = "Show", int? tmdbId = TmdbId) =>
        new(id, name, $"/media/{name}",
            tmdbId is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["Tmdb"] = tmdbId.ToString()! });

    private static JellyfinEpisode Ep(int? season, int? episode, bool isVirtual = false, string seriesId = ShowId) =>
        new(seriesId, season, episode, isVirtual);

    private static Collection WithFiles() => new() { Files = [new TelegramFile { Filename = "x.mkv", Filesize = 1 }] };

    private static Series Catalogue(int id = 7, int? tmdbId = TmdbId, params Season[] seasons) =>
        new() { Id = id, TmdbId = tmdbId, Seasons = seasons.ToList() };

    private static Season Season(int number, Collection[]? packs = null, params Episode[] episodes) =>
        new() { SeasonNumber = number, Collections = (packs ?? []).ToList(), Episodes = episodes.ToList() };

    private static Episode Episode(int number, params Collection[] collections) =>
        new() { EpisodeNumber = number, Collections = collections.ToList() };

    private static SeriesCoverage Single(IEnumerable<JellyfinEpisode> episodes, params Series[] catalogue) =>
        Assert.Single(SeriesCoverageRules.Compute([Show()], episodes, catalogue));

    [Fact]
    public void An_episode_collection_backs_only_its_own_episode()
    {
        var coverage = Single(
            [Ep(1, 1), Ep(1, 2), Ep(2, 1)],
            Catalogue(seasons: [Season(1, null, Episode(1, WithFiles())), Season(2, null, Episode(2, WithFiles()))]));

        Assert.Equal(3, coverage.EpisodesTotal);
        Assert.Equal(1, coverage.EpisodesBacked);
        Assert.Equal(["S01E02", "S02E01"], coverage.Missing);
        Assert.Equal(7, coverage.SeriesId);
        Assert.Equal(TmdbId, coverage.TmdbId);
    }

    [Fact]
    public void A_season_pack_backs_every_episode_of_its_season()
    {
        var coverage = Single(
            [Ep(1, 1), Ep(1, 2), Ep(1, 3), Ep(2, 1)],
            Catalogue(seasons: [Season(1, [WithFiles()])]));

        Assert.Equal(4, coverage.EpisodesTotal);
        Assert.Equal(3, coverage.EpisodesBacked);
        Assert.Equal(["S02E01"], coverage.Missing);
    }

    [Fact]
    public void Virtual_episodes_are_not_counted()
    {
        var coverage = Single(
            [Ep(1, 1), Ep(1, 2, isVirtual: true), Ep(1, 3, isVirtual: true)],
            Catalogue(seasons: [Season(1, null, Episode(1, WithFiles()))]));

        Assert.Equal(1, coverage.EpisodesTotal);
        Assert.Equal(1, coverage.EpisodesBacked);
        Assert.Empty(coverage.Missing);
    }

    [Fact]
    public void Collections_without_files_back_nothing()
    {
        var coverage = Single(
            [Ep(1, 1), Ep(1, 2)],
            Catalogue(seasons: [Season(1, [new Collection()], Episode(1, new Collection()))]));

        Assert.Equal(0, coverage.EpisodesBacked);
    }

    [Fact]
    public void A_series_without_a_catalogue_match_has_nothing_backed()
    {
        var coverage = Single(
            [Ep(1, 1), Ep(1, 2)],
            Catalogue(tmdbId: 999, seasons: [Season(1, [WithFiles()])]));

        Assert.Null(coverage.SeriesId);
        Assert.Equal(2, coverage.EpisodesTotal);
        Assert.Equal(0, coverage.EpisodesBacked);
        Assert.Equal(["S01E01", "S01E02"], coverage.Missing);
    }

    [Fact]
    public void A_series_without_a_tmdb_id_is_never_matched()
    {
        var coverage = Assert.Single(SeriesCoverageRules.Compute(
            [Show(tmdbId: null)], [Ep(1, 1)], [Catalogue(tmdbId: null, seasons: [Season(1, [WithFiles()])])]));

        Assert.Null(coverage.TmdbId);
        Assert.Null(coverage.SeriesId);
        Assert.Equal(0, coverage.EpisodesBacked);
    }

    [Fact]
    public void Specials_count_like_any_other_season()
    {
        var coverage = Single(
            [Ep(0, 1), Ep(0, 2), Ep(1, 1)],
            Catalogue(seasons: [Season(0, null, Episode(2, WithFiles())), Season(1, [WithFiles()])]));

        Assert.Equal(3, coverage.EpisodesTotal);
        Assert.Equal(2, coverage.EpisodesBacked);
        Assert.Equal(["S00E01"], coverage.Missing);
    }

    [Fact]
    public void Unnumbered_episodes_count_as_missing_with_question_marks()
    {
        var coverage = Single([Ep(null, 4), Ep(1, null)], Catalogue(seasons: [Season(1, [WithFiles()])]));

        Assert.Equal(2, coverage.EpisodesTotal);
        Assert.Equal(1, coverage.EpisodesBacked);
        Assert.Equal(["S??E04"], coverage.Missing);
    }

    [Fact]
    public void Missing_codes_are_capped_but_the_counts_are_not()
    {
        var episodes = Enumerable.Range(1, SeriesCoverageRules.MissingLimit + 10).Select(n => Ep(1, n)).ToList();

        var coverage = Single(episodes);

        Assert.Equal(SeriesCoverageRules.MissingLimit + 10, coverage.EpisodesTotal);
        Assert.Equal(0, coverage.EpisodesBacked);
        Assert.Equal(SeriesCoverageRules.MissingLimit, coverage.Missing.Count);
        Assert.Equal("S01E01", coverage.Missing[0]);
    }

    [Fact]
    public void Episodes_are_attributed_to_their_own_series()
    {
        var result = SeriesCoverageRules.Compute(
            [Show("a", "Alpha"), Show("b", "Beta", tmdbId: 2)],
            [Ep(1, 1, seriesId: "a"), Ep(1, 1, seriesId: "b"), Ep(1, 2, seriesId: "b")],
            [Catalogue(seasons: [Season(1, [WithFiles()])])]);

        Assert.Equal(["Alpha", "Beta"], result.Select(c => c.Name));
        Assert.Equal((1, 1), (result[0].EpisodesTotal, result[0].EpisodesBacked));
        Assert.Equal((2, 0), (result[1].EpisodesTotal, result[1].EpisodesBacked));
    }

    [Fact]
    public void A_series_with_no_real_episodes_reports_zero_of_zero()
    {
        var coverage = Single([Ep(1, 1, isVirtual: true)], Catalogue(seasons: [Season(1, [WithFiles()])]));

        Assert.Equal(0, coverage.EpisodesTotal);
        Assert.Equal(0, coverage.EpisodesBacked);
    }
}
