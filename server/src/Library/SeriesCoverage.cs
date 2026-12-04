namespace Cinegram.Library;

/// <summary>
/// How much of one Jellyfin series has a copy on Telegram. <see cref="SeriesId"/> is the catalogue
/// series matched by TMDB id, null when there is none. <see cref="Missing"/> lists the codes
/// (SxxEyy) of the first <see cref="SeriesCoverageRules.MissingLimit"/> episodes without a copy;
/// the full count is <see cref="EpisodesTotal"/> minus <see cref="EpisodesBacked"/>.
/// </summary>
public sealed record SeriesCoverage(
    string JellyfinId,
    string Name,
    int? TmdbId,
    int? SeriesId,
    int EpisodesTotal,
    int EpisodesBacked,
    IReadOnlyList<string> Missing);
