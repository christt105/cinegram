namespace Cinegram.Titles;

/// <summary>
/// What the web's title page shows about a movie or series, from Jellyfin when the title is there
/// and from TMDB otherwise (<see cref="Source"/>). Fields of the other media type are null:
/// <see cref="Directors"/> and <see cref="Studios"/> for a series, <see cref="Creators"/>,
/// <see cref="Networks"/>, <see cref="Seasons"/> and <see cref="Episodes"/> for a movie.
/// <see cref="OriginalTitle"/> is only set when it differs from <see cref="Title"/>. Image URLs are
/// absolute TMDB URLs or relative paths through the <c>/api/jellyfin</c> proxy.
/// </summary>
public sealed record TitleInfo(
    int TmdbId,
    string MediaType,
    string Source,
    string? Title,
    string? OriginalTitle,
    int? Year,
    string? ReleaseDate,
    string? FirstAirDate,
    int? RuntimeMinutes,
    string? Certification,
    IReadOnlyList<string> Genres,
    double? Rating,
    int? VoteCount,
    string? Tagline,
    string? Overview,
    IReadOnlyList<string>? Directors,
    IReadOnlyList<string>? Creators,
    IReadOnlyList<TitleCastMember> Cast,
    IReadOnlyList<string>? Studios,
    IReadOnlyList<string>? Networks,
    string? BackdropUrl,
    string? PosterUrl,
    int? Seasons,
    int? Episodes,
    string? JellyfinId = null,
    int? MovieId = null,
    int? SeriesId = null);
