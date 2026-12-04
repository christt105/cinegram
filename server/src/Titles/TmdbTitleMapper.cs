using System.Globalization;
using System.Text.Json;

namespace Cinegram.Titles;

/// <summary>Turns TMDB details (with credits and age ratings appended) into a <see cref="TitleInfo"/>.</summary>
public static class TmdbTitleMapper
{
    public const string BackdropBase = "https://image.tmdb.org/t/p/w1280";
    public const string PosterBase = "https://image.tmdb.org/t/p/w500";
    public const string ProfileBase = "https://image.tmdb.org/t/p/w185";

    private const string FallbackRegion = "US";

    /// <summary>The certification is the one of the region in <paramref name="language"/>
    /// (<c>es-ES</c> gives Spain), else the United States one.</summary>
    public static TitleInfo Map(JsonElement details, string mediaType, int tmdbId, string language)
    {
        var movie = mediaType == "movie";
        var title = Text(details, movie ? "title" : "name");
        var original = Text(details, movie ? "original_title" : "original_name");
        var date = Text(details, movie ? "release_date" : "first_air_date");
        var credits = details.TryGetProperty("credits", out var c) ? c : default;
        var rating = Decimal(details, "vote_average");
        var votes = Number(details, "vote_count");

        return new TitleInfo(
            tmdbId,
            mediaType,
            "tmdb",
            title,
            original is not null && original != title ? original : null,
            date is { Length: >= 4 } && int.TryParse(date[..4], CultureInfo.InvariantCulture, out var year) ? year : null,
            movie ? date : null,
            movie ? null : date,
            movie ? Number(details, "runtime") : EpisodeRuntime(details),
            Certification(details, movie, Regions(language)),
            Names(Array(details, "genres")),
            votes is > 0 ? rating : null,
            votes,
            Text(details, "tagline"),
            Text(details, "overview"),
            movie ? Names(Array(credits, "crew").Where(p => Text(p, "job") == "Director")) : null,
            movie ? null : Names(Array(details, "created_by")),
            Array(credits, "cast").Take(JellyfinTitleMapper.CastSize).Select(Cast).ToList(),
            movie ? Names(Array(details, "production_companies")) : null,
            movie ? null : Names(Array(details, "networks")),
            Text(details, "backdrop_path") is { } backdrop ? BackdropBase + backdrop : null,
            Text(details, "poster_path") is { } poster ? PosterBase + poster : null,
            movie ? null : Number(details, "number_of_seasons"),
            movie ? null : Number(details, "number_of_episodes"));
    }

    private static string[] Regions(string language)
    {
        var dash = language.IndexOf('-');
        var region = dash > 0 && dash < language.Length - 1 ? language[(dash + 1)..].ToUpperInvariant() : null;
        return region is null || region == FallbackRegion ? [FallbackRegion] : [region, FallbackRegion];
    }

    private static string? Certification(JsonElement details, bool movie, string[] regions)
    {
        var results = details.TryGetProperty(movie ? "release_dates" : "content_ratings", out var ratings)
            ? Array(ratings, "results").ToList()
            : [];

        foreach (var region in regions)
        {
            var entry = results.FirstOrDefault(r => Text(r, "iso_3166_1") == region);
            if (entry.ValueKind != JsonValueKind.Object) continue;

            var certification = movie
                ? Array(entry, "release_dates").Select(d => Text(d, "certification")).FirstOrDefault(t => t is not null)
                : Text(entry, "rating");
            if (certification is not null) return certification;
        }

        return null;
    }

    private static int? EpisodeRuntime(JsonElement details) =>
        Array(details, "episode_run_time").Where(r => r.ValueKind == JsonValueKind.Number)
            .Select(r => (int?)r.GetInt32()).FirstOrDefault(r => r > 0)
        ?? (details.TryGetProperty("last_episode_to_air", out var last) ? Number(last, "runtime") : null)
        ?? (details.TryGetProperty("next_episode_to_air", out var next) ? Number(next, "runtime") : null);

    private static TitleCastMember Cast(JsonElement person) => new(
        Text(person, "name") ?? "",
        Text(person, "character"),
        Text(person, "profile_path") is { } path ? ProfileBase + path : null);

    private static List<string> Names(IEnumerable<JsonElement> items) =>
        items.Select(i => Text(i, "name")).OfType<string>().Distinct().ToList();

    private static string? Text(JsonElement e, string property) => JellyfinTitleMapper.Text(e, property);

    private static IEnumerable<JsonElement> Array(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    private static int? Number(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) && n > 0
            ? n
            : null;

    private static double? Decimal(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? Math.Round(value.GetDouble(), 1)
            : null;
}
