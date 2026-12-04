using System.Globalization;
using System.Text.Json;

namespace Cinegram.Titles;

/// <summary>Turns a Jellyfin BaseItemDto into a <see cref="TitleInfo"/>, with images through the
/// <c>/api/jellyfin</c> proxy.</summary>
public static class JellyfinTitleMapper
{
    public const int CastSize = 8;

    private const string ProxyPrefix = "/api/jellyfin/Items/";

    /// <summary><paramref name="children"/> is the series' seasons and episodes, which give the
    /// season and episode counts; specials (season 0) are not counted.</summary>
    public static TitleInfo Map(JsonElement item, string mediaType, int tmdbId, JsonElement? children = null)
    {
        var id = Text(item, "Id")!;
        var movie = mediaType == "movie";
        var title = Text(item, "Name");
        var original = Text(item, "OriginalTitle");
        var premiere = Date(Text(item, "PremiereDate"));
        var people = Array(item, "People").ToList();
        var studios = Array(item, "Studios").Select(s => Text(s, "Name")).OfType<string>().Distinct().ToList();

        return new TitleInfo(
            tmdbId,
            mediaType,
            "jellyfin",
            title,
            original is not null && original != title ? original : null,
            Number(item, "ProductionYear") ?? Year(premiere),
            movie ? premiere : null,
            movie ? null : premiere,
            RuntimeMinutes(item),
            Text(item, "OfficialRating"),
            Strings(item, "Genres"),
            Decimal(item, "CommunityRating"),
            null,
            Strings(item, "Taglines").FirstOrDefault(),
            Text(item, "Overview"),
            movie ? Names(people, "Director") : null,
            movie ? null : Names(people, "Creator"),
            people.Where(p => Text(p, "Type") == "Actor").Take(CastSize).Select(Cast).ToList(),
            movie ? studios : null,
            movie ? null : studios,
            BackdropUrl(item, id),
            item.TryGetProperty("ImageTags", out var tags) && tags.ValueKind == JsonValueKind.Object
                && Text(tags, "Primary") is { } primary
                ? Image(id, "Primary", primary)
                : null,
            movie || children is not { } c ? null : Count(c, "Season", "IndexNumber"),
            movie || children is not { } e ? null : Count(e, "Episode", "ParentIndexNumber"),
            JellyfinId: id);
    }

    public static string? Text(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static TitleCastMember Cast(JsonElement person) => new(
        Text(person, "Name") ?? "",
        Text(person, "Role"),
        Text(person, "Id") is { } personId && Text(person, "PrimaryImageTag") is { } tag
            ? Image(personId, "Primary", tag)
            : null);

    private static string? BackdropUrl(JsonElement item, string id) =>
        Array(item, "BackdropImageTags").Select(t => t.ValueKind == JsonValueKind.String ? t.GetString() : null)
            .FirstOrDefault() is { Length: > 0 } tag
            ? Image(id, "Backdrop", tag)
            : null;

    private static string Image(string itemId, string type, string tag) =>
        $"{ProxyPrefix}{itemId}/Images/{type}?tag={Uri.EscapeDataString(tag)}";

    private static int? RuntimeMinutes(JsonElement item) =>
        item.TryGetProperty("RunTimeTicks", out var ticks) && ticks.ValueKind == JsonValueKind.Number
        && ticks.TryGetInt64(out var value) && value > 0
            ? (int)Math.Round(TimeSpan.FromTicks(value).TotalMinutes)
            : null;

    private static int Count(JsonElement children, string type, string numberProperty) =>
        Array(children, "Items").Count(i => Text(i, "Type") == type && Number(i, numberProperty) is > 0);

    private static List<string> Names(IEnumerable<JsonElement> people, string type) =>
        people.Where(p => Text(p, "Type") == type).Select(p => Text(p, "Name")).OfType<string>().Distinct().ToList();

    private static List<string> Strings(JsonElement e, string property) =>
        Array(e, property).Where(v => v.ValueKind == JsonValueKind.String)
            .Select(v => v.GetString()).OfType<string>().Where(s => s.Length > 0).ToList();

    private static IEnumerable<JsonElement> Array(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    private static int? Number(JsonElement e, string property) =>
        e.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n)
            ? n
            : null;

    private static double? Decimal(JsonElement e, string property) =>
        e.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number ? Math.Round(value.GetDouble(), 1) : null;

    private static string? Date(string? timestamp) =>
        timestamp is { Length: >= 10 } && DateOnly.TryParseExact(timestamp[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : null;

    private static int? Year(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date[..4], CultureInfo.InvariantCulture, out var year) ? year : null;
}
