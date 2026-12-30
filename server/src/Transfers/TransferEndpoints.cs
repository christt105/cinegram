using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Cinegram.Data;
using Cinegram.Jellyfin;
using Cinegram.MediaFiles;
using Cinegram.Versions;
using Cinegram.Watch;

namespace Cinegram.Transfers;

/// <summary>The transfers API: queueing downloads and uploads, the queue views, and cancelling or
/// retrying a task. Queueing wakes the matching service straight away.</summary>
public static class TransferEndpoints
{
    public record DownloadEnqueueRequest([property: JsonPropertyName("name_suffix")] string? NameSuffix);

    /// <summary>
    /// Optional body of the season and series enqueue: <c>version</c> chooses the season's version,
    /// <c>versions</c> one per season number for a series, and <c>fill_gaps</c> (default true) takes
    /// the episodes the chosen version lacks from the next version.
    /// </summary>
    public record VersionEnqueueRequest(
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("versions")] Dictionary<string, string>? Versions,
        [property: JsonPropertyName("fill_gaps")] bool? FillGaps);

    public record UploadEnqueueRequest(
        [property: JsonPropertyName("jellyfin_id")] string? JellyfinId,
        [property: JsonPropertyName("tmdb_id")] int? TmdbId,
        [property: JsonPropertyName("media_type")] string? MediaType,
        [property: JsonPropertyName("path")] string? Path,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("year")] int? Year);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/tasks/downloads", async (TransferListing listing, CancellationToken ct) =>
            Json(await listing.DownloadHistoryAsync(ct)));

        app.MapGet("/tasks/uploads", async (TransferListing listing, CancellationToken ct) =>
            Json(await listing.UploadHistoryAsync(ct)));

        app.MapDelete("/tasks/completed", async (TransferTasks tasks, CancellationToken ct) =>
        {
            var (downloads, uploads) = await tasks.ClearCompletedAsync(ct);
            return Json(new { status = "ok", cleared_downloads = downloads, cleared_uploads = uploads });
        });

        app.MapPost("/downloads/enqueue/collection/{collectionId:int}",
            async (int collectionId, HttpRequest http, TransferTasks tasks, CancellationToken ct) =>
            {
                DownloadEnqueueRequest? request;
                try
                {
                    request = await ReadOptionalJsonAsync<DownloadEnqueueRequest>(http, ct);
                }
                catch (JsonException)
                {
                    return Error(422, "Invalid JSON body");
                }

                return await tasks.EnqueueCollectionAsync(collectionId, request?.NameSuffix, ct)
                    ? Status("ok", "Enqueued collection")
                    : Status("ignored", "Collection already in queue or empty");
            });

        app.MapPost("/downloads/enqueue/series/{seriesId:int}",
            async (int seriesId, HttpRequest http, TransferTasks tasks, SeriesVersions versions, CancellationToken ct) =>
            {
                const string message = "Enqueued {0} collections for series";
                VersionEnqueueRequest? request;
                try
                {
                    request = await ReadOptionalJsonAsync<VersionEnqueueRequest>(http, ct);
                }
                catch (JsonException)
                {
                    return Error(422, "Invalid JSON body");
                }

                if (request is null)
                    return Enqueued(await tasks.EnqueueSeriesAsync(seriesId, ct), count => string.Format(message, count));

                var choices = new Dictionary<int, string>();
                foreach (var (season, key) in request.Versions ?? [])
                {
                    if (!int.TryParse(season, out var number))
                        return Error(422, "versions must be keyed by season number");
                    choices[number] = key;
                }

                return await EnqueueVersionsAsync(seriesId, new VersionSelection(null, choices, request.FillGaps ?? true),
                    tasks, versions, count => string.Format(message, count), ct);
            });

        app.MapPost("/downloads/enqueue/series/{seriesId:int}/season/{seasonNumber:int}",
            async (int seriesId, int seasonNumber, HttpRequest http, TransferTasks tasks, SeriesVersions versions,
                CancellationToken ct) =>
            {
                string Message(int count) => $"Enqueued {count} collections for season {seasonNumber}";
                VersionEnqueueRequest? request;
                try
                {
                    request = await ReadOptionalJsonAsync<VersionEnqueueRequest>(http, ct);
                }
                catch (JsonException)
                {
                    return Error(422, "Invalid JSON body");
                }

                if (request is null)
                    return Enqueued(await tasks.EnqueueSeasonAsync(seriesId, seasonNumber, ct), Message);

                var choices = string.IsNullOrEmpty(request.Version)
                    ? new Dictionary<int, string>()
                    : new Dictionary<int, string> { [seasonNumber] = request.Version };
                return await EnqueueVersionsAsync(seriesId,
                    new VersionSelection(seasonNumber, choices, request.FillGaps ?? true), tasks, versions, Message, ct);
            });

        app.MapPost("/downloads/enqueue/series/{seriesId:int}/season/{seasonNumber:int}/episode/{episodeNumber:int}",
            async (int seriesId, int seasonNumber, int episodeNumber, TransferTasks tasks, CancellationToken ct) =>
            {
                var outcome = await tasks.EnqueueEpisodeAsync(seriesId, seasonNumber, episodeNumber, ct);
                if (outcome.Error == TransferTasks.EnqueueError.None && outcome.Count == 0)
                    return Status("ignored", "Episode collection already enqueued or not found");
                return Enqueued(outcome, _ => "Enqueued episode");
            });

        app.MapGet("/downloads/queue", async (TransferListing listing, CancellationToken ct) =>
            Json(await listing.DownloadQueueAsync(ct)));

        app.MapDelete("/downloads/{taskId:int}", async (int taskId, TransferTasks tasks, CancellationToken ct) =>
            await tasks.DeleteDownloadAsync(taskId, ct) ? Status("ok") : Error(404, "Task not found"));

        app.MapPost("/downloads/{taskId:int}/retry", async (int taskId, TransferTasks tasks, CancellationToken ct) =>
            await tasks.RetryDownloadAsync(taskId, ct) ? Status("ok") : Error(404, "Download task not found"));

        app.MapPost("/uploads/enqueue", async ([FromBody] UploadEnqueueRequest? request, TransferTasks tasks,
            JellyfinSettings jellyfin, LibraryPaths library, CancellationToken ct) =>
        {
            if (request is not { JellyfinId: { } jellyfinId, MediaType: { } mediaType, Path: { } path, Title: { } title })
                return Error(422, "jellyfin_id, media_type, path and title are required");
            if (!UploadSourcePath.TryResolve(path, jellyfin.PathMappings, library, out _))
                return Error(422, "path must be a file or folder inside a mapped Jellyfin library");

            var queued = await tasks.EnqueueUploadAsync(
                new TransferTasks.UploadRequest(jellyfinId, request.TmdbId, mediaType, path, title, request.Year), ct);
            return queued ? Status("ok") : Status("ignored", "Already in upload queue");
        });

        app.MapGet("/uploads/queue", async (TransferListing listing, CancellationToken ct) =>
            Json(await listing.UploadQueueAsync(ct)));

        app.MapDelete("/uploads/{taskId:int}", async (int taskId, TransferTasks tasks, CancellationToken ct) =>
            await tasks.DeleteUploadAsync(taskId, ct) ? Status("ok") : Error(404, "Task not found"));

        app.MapPost("/uploads/{taskId:int}/retry", async (int taskId, TransferTasks tasks, CancellationToken ct) =>
            await tasks.RetryUploadAsync(taskId, ct) ? Status("ok") : Error(404, "Upload task not found"));
    }

    /// <summary>The body is optional and, as in the backend, read as JSON whatever its content type.</summary>
    private static async Task<T?> ReadOptionalJsonAsync<T>(HttpRequest http, CancellationToken ct) where T : class
    {
        using var reader = new StreamReader(http.Body);
        var body = await reader.ReadToEndAsync(ct);
        return string.IsNullOrWhiteSpace(body) ? null : JsonSerializer.Deserialize<T>(body);
    }

    /// <summary>Queues what the download plan of the chosen versions takes and answers with the plan,
    /// so the caller sees what was queued and what was left out.</summary>
    private static async Task<IResult> EnqueueVersionsAsync(int seriesId, VersionSelection selection, TransferTasks tasks,
        SeriesVersions versions, Func<int, string> message, CancellationToken ct)
    {
        var result = await versions.PlanAsync(seriesId, selection, ct);
        if (result.Value is not { } plan) return VersionEndpoints.Failure(result.Error, result.Season);

        var enqueued = await tasks.EnqueueCollectionsAsync(
            plan.Seasons.SelectMany(s => s.Collections).Select(c => c.Id), ct);
        return Json(new
        {
            status = "ok",
            message = message(enqueued.Count),
            enqueued = enqueued.Count,
            enqueued_ids = enqueued,
            plan,
        });
    }

    private static IResult Enqueued(TransferTasks.EnqueueOutcome outcome, Func<int, string> message) =>
        outcome.Error switch
        {
            TransferTasks.EnqueueError.SeriesNotFound => Error(404, "Series not found"),
            TransferTasks.EnqueueError.SeasonNotFound => Error(404, "Season not found"),
            TransferTasks.EnqueueError.EpisodeNotFound => Error(404, "Episode not found"),
            _ => Status("ok", message(outcome.Count)),
        };

    private static IResult Status(string status, string? message = null) =>
        message is null ? Json(new { status }) : Json(new { status, message });

    private static IResult Json(object value) => Results.Json(value, WatchEndpoints.Json);

    private static IResult Error(int statusCode, string detail) =>
        Results.Json(new { detail }, WatchEndpoints.Json, statusCode: statusCode);
}
