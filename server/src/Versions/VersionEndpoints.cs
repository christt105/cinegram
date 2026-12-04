using System.Globalization;
using System.Text.Json.Serialization;
using Cinegram.Watch;

namespace Cinegram.Versions;

/// <summary>
/// The versions of a series per season, renaming a version, and the read-only download plan the
/// web's confirmation shows before queueing. Moving one collection to another version needs no
/// endpoint of its own: it is <c>PATCH /api/collections/{id}</c> with the target version's label as
/// <c>notes</c>.
/// </summary>
public static class VersionEndpoints
{
    public record RenameRequest(
        [property: JsonPropertyName("key")] string? Key,
        [property: JsonPropertyName("label")] string? Label);

    private const string VersionParameterPrefix = "version_";

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/series/{id:int}/versions", async (int id, SeriesVersions versions, CancellationToken ct) =>
            await versions.ListAsync(id, ct) is { } seasons
                ? Json(new { series_id = id, seasons })
                : Error(404, "Series not found"));

        app.MapPost("/series/{id:int}/seasons/{seasonNumber:int}/versions/rename",
            async (int id, int seasonNumber, RenameRequest? request, SeriesVersions versions, CancellationToken ct) =>
            {
                if (request is not { Key: { Length: > 0 } key })
                    return Error(422, "key is required");

                var result = await versions.RenameAsync(id, seasonNumber, key, request.Label, ct);
                return result.Value is { } season ? Json(season) : Failure(result.Error, result.Season);
            });

        app.MapGet("/series/{id:int}/download-plan", async (int id, HttpRequest http, SeriesVersions versions, CancellationToken ct) =>
        {
            if (!TryReadSelection(http.Query, out var selection, out var error))
                return Error(422, error);

            var result = await versions.PlanAsync(id, selection, ct);
            return result.Value is { } plan ? Json(plan) : Failure(result.Error, result.Season);
        });
    }

    public static IResult Failure(VersionError error, int? season) => error switch
    {
        VersionError.SeriesNotFound => Error(404, "Series not found"),
        VersionError.SeasonNotFound => Error(404, "Season not found"),
        _ => Error(404, $"Version not found in season {season}"),
    };

    /// <summary>
    /// <c>season</c> and <c>version</c> choose one season; without <c>season</c> the plan covers the
    /// whole series and <c>version_N</c> chooses the version of season N. <c>fill_gaps</c> defaults
    /// to true.
    /// </summary>
    private static bool TryReadSelection(IQueryCollection query, out VersionSelection selection, out string error)
    {
        selection = new VersionSelection(null, new Dictionary<int, string>(), true);
        error = "";

        int? season = null;
        if (query.TryGetValue("season", out var seasonValue))
        {
            if (!int.TryParse(seasonValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                error = "season must be an integer";
                return false;
            }
            season = number;
        }

        var fillGaps = true;
        if (query.TryGetValue("fill_gaps", out var fillValue) && !TryParseBool(fillValue.ToString(), out fillGaps))
        {
            error = "fill_gaps must be true or false";
            return false;
        }

        var choices = new Dictionary<int, string>();
        if (query.TryGetValue("version", out var version) && !string.IsNullOrEmpty(version))
        {
            if (season is not { } chosenSeason)
            {
                error = "version needs season; use version_N for a whole-series plan";
                return false;
            }
            choices[chosenSeason] = version.ToString();
        }

        foreach (var (name, value) in query)
        {
            if (!name.StartsWith(VersionParameterPrefix, StringComparison.Ordinal) || string.IsNullOrEmpty(value)) continue;
            if (!int.TryParse(name[VersionParameterPrefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                error = $"{name} must name a season number, as in version_2";
                return false;
            }
            choices[number] = value.ToString();
        }

        selection = new VersionSelection(season, choices, fillGaps);
        return true;
    }

    private static bool TryParseBool(string value, out bool result)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "true" or "1" or "yes":
                result = true;
                return true;
            case "false" or "0" or "no":
                result = false;
                return true;
            default:
                result = false;
                return false;
        }
    }

    private static IResult Json(object value) => Results.Json(value, WatchEndpoints.Json);

    private static IResult Error(int statusCode, string detail) =>
        Results.Json(new { detail }, WatchEndpoints.Json, statusCode: statusCode);
}
