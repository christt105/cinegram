namespace Cinegram.Tmdb;

/// <summary>Every poster TMDB has for a title, in any language, with the ISO 639-1 code of the
/// title's original language.</summary>
public sealed record TmdbPosters(string? OriginalLanguage, IReadOnlyList<TmdbPoster> Posters)
{
    public static readonly TmdbPosters None = new(null, []);
}
