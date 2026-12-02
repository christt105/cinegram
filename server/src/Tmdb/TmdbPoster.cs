namespace Cinegram.Tmdb;

/// <summary>A poster TMDB has for a title. <see cref="Language"/> is the ISO 639-1 code of its
/// text, or null for a poster without text.</summary>
public sealed record TmdbPoster(string FilePath, string? Language);
