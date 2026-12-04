namespace Cinegram.Tmdb;

/// <summary>The two kinds of title TMDB knows, as its API names them.</summary>
public static class TmdbMediaType
{
    /// <summary>"movie" or "tv"; Jellyfin's "series" counts as "tv". Null for anything else.</summary>
    public static string? Normalize(string? mediaType) => mediaType?.Trim().ToLowerInvariant() switch
    {
        "movie" => "movie",
        "tv" or "series" => "tv",
        _ => null,
    };
}
