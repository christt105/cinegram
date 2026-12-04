using System.Globalization;
using Cinegram.Data;
using Cinegram.Jellyfin;

namespace Cinegram.Library;

/// <summary>
/// Measures, per Jellyfin series, which of its episodes have a copy in the catalogue. Only episodes
/// with a video file count. An episode is backed when the catalogue series with the same TMDB id has
/// a collection with files for that season and episode, or a season pack with files for its season.
/// Specials (season 0) are left out: they often mix OVAs with unrelated shows. Pure, so it is tested
/// without Jellyfin or a database.
/// </summary>
public static class SeriesCoverageRules
{
    public const int MissingLimit = 50;

    /// <summary>The season number Jellyfin gives to specials.</summary>
    public const int SpecialsSeason = 0;

    public static List<SeriesCoverage> Compute(
        IEnumerable<JellyfinItem> jellyfinSeries, IEnumerable<JellyfinEpisode> episodes, IEnumerable<Series> catalogue)
    {
        var catalogueByTmdb = catalogue
            .Where(s => s.TmdbId is not null)
            .GroupBy(s => s.TmdbId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Id).ToList());

        var episodesBySeries = episodes
            .Where(e => !e.IsVirtual && e.SeasonNumber != SpecialsSeason)
            .GroupBy(e => e.SeriesId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var result = new List<SeriesCoverage>();

        foreach (var series in jellyfinSeries)
        {
            var tmdbId = int.TryParse(series.TmdbId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                ? id
                : (int?)null;
            var matches = tmdbId is { } key ? catalogueByTmdb.GetValueOrDefault(key) ?? [] : [];
            var own = episodesBySeries.GetValueOrDefault(series.Id) ?? [];

            var seasonPacks = matches
                .SelectMany(s => s.Seasons)
                .Where(se => se.Collections.Any(HasFiles))
                .Select(se => se.SeasonNumber)
                .ToHashSet();
            var episodeCopies = matches
                .SelectMany(s => s.Seasons)
                .SelectMany(se => se.Episodes
                    .Where(e => e.Collections.Any(HasFiles))
                    .Select(e => (se.SeasonNumber, e.EpisodeNumber)))
                .ToHashSet();

            var missing = own
                .Where(e => !IsBacked(e, seasonPacks, episodeCopies))
                .OrderBy(e => e.SeasonNumber ?? int.MaxValue)
                .ThenBy(e => e.EpisodeNumber ?? int.MaxValue)
                .ToList();

            result.Add(new SeriesCoverage(
                series.Id,
                series.Name,
                tmdbId,
                matches.FirstOrDefault()?.Id,
                own.Count,
                own.Count - missing.Count,
                missing.Take(MissingLimit).Select(Code).ToList()));
        }

        return result.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The episode code shown to people, with "??" for a number Jellyfin does not know.</summary>
    public static string Code(JellyfinEpisode episode) =>
        $"S{Two(episode.SeasonNumber)}E{Two(episode.EpisodeNumber)}";

    private static string Two(int? number) =>
        number?.ToString("00", CultureInfo.InvariantCulture) ?? "??";

    private static bool HasFiles(Collection collection) => collection.Files.Count > 0;

    private static bool IsBacked(
        JellyfinEpisode episode, HashSet<int> seasonPacks, HashSet<(int, int)> episodeCopies) =>
        episode.SeasonNumber is { } season &&
        (seasonPacks.Contains(season) ||
         episode.EpisodeNumber is { } number && episodeCopies.Contains((season, number)));
}
