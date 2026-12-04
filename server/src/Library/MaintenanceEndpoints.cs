using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Cinegram.Backups;
using Cinegram.Data;
using Cinegram.Infrastructure;
using Cinegram.Tmdb;
using Cinegram.Transfers;
using Cinegram.Watch;

namespace Cinegram.Library;

/// <summary>The web's maintenance API: database backup, orphaned collections and the report of
/// where the archive's files were forwarded from.</summary>
public static class MaintenanceEndpoints
{
    public sealed record OrphanFileOut(int Id, string Filename, long Filesize);

    /// <summary><see cref="SearchQuery"/> is the title the release-name parser reads from the
    /// first file's name, to seed a TMDB search.</summary>
    public sealed record OrphanOut(
        int Id, string? Name, string? Quality, int FilesCount, List<OrphanFileOut> Files, string SearchQuery);

    public sealed record BatchResult(int CollectionId, string Status, string? Error = null);

    public record BatchRequest(
        [property: JsonPropertyName("collection_ids")] List<int>? CollectionIds,
        [property: JsonPropertyName("tmdb_id")] int? TmdbId,
        [property: JsonPropertyName("media_type")] string? MediaType = null);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/maintenance/backup", async (DatabaseBackup backup, CancellationToken ct) =>
        {
            try
            {
                return Results.File(await backup.OpenSnapshotAsync(ct), "application/octet-stream",
                    DatabaseBackup.FileName(DateTime.UtcNow));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log.Error("[Maintenance] Database backup failed", ex);
                return Error(500, "Backup failed");
            }
        });

        app.MapGet("/maintenance/orphans", async (Catalog catalog, CancellationToken ct) =>
            Json((await catalog.ListOrphansAsync(ct)).Select(c => new OrphanOut(c.Id, c.Name, c.Quality, c.Files.Count,
                c.Files.Select(f => new OrphanFileOut(f.Id, f.Filename, f.Filesize)).ToList(),
                ReleaseNameParser.Parse(c.Files.OrderBy(f => f.Id).FirstOrDefault()?.Filename ?? c.Name ?? "").CleanName))));

        app.MapPost("/maintenance/identify-batch", async ([FromBody] BatchRequest? request, CatalogIdentifier identifier,
            CancellationToken ct) =>
        {
            if (request is not { CollectionIds: { } ids, TmdbId: { } tmdbId })
                return Error(422, "collection_ids and tmdb_id are required");
            if (request.MediaType is not null && TmdbMediaType.Normalize(request.MediaType) is null)
                return Error(422, "media_type must be movie or tv");

            var results = new List<BatchResult>();
            foreach (var id in ids)
            {
                results.Add(await identifier.IdentifyAsync(id, new CatalogIdentifier.Request(tmdbId, request.MediaType), ct) switch
                {
                    CatalogIdentifier.IdentifyResult.Linked => new BatchResult(id, "success"),
                    CatalogIdentifier.IdentifyResult.CollectionNotFound => new BatchResult(id, "error", "Collection not found"),
                    CatalogIdentifier.IdentifyResult.LookupFailed => new BatchResult(id, "error", "TMDB request failed"),
                    _ => new BatchResult(id, "error", "TMDB id not found"),
                });
            }

            return Json(new { status = "ok", results });
        });

        app.MapPost("/maintenance/delete-batch", async ([FromBody] BatchRequest? request, Catalog catalog,
            CancellationToken ct) =>
        {
            if (request is not { CollectionIds: { } ids }) return Error(422, "collection_ids is required");

            await catalog.DeleteCollectionsAsync(ids, ct);
            return Json(new { status = "ok" });
        });

        app.MapPost("/maintenance/backfill-user-messages", async (HttpContext http, bool? full, CancellationToken ct) =>
        {
            if (http.RequestServices.GetService<UserMessageBackfill>() is not { } backfill)
                return Error(409, "Telegram is not running");

            var result = await backfill.RunAsync(full ?? false, ct);
            return result.Outcome switch
            {
                BackfillOutcome.NoAccount => Error(409, "No account session"),
                BackfillOutcome.AlreadyRunning => Error(409, "A backfill pass is already running"),
                _ => Json(new
                {
                    status = "ok",
                    full = result.Full,
                    scanned = result.Scanned,
                    matched = result.Matched,
                    updated = result.Updated,
                    stillMissing = result.StillMissing,
                }),
            };
        });

        app.MapGet("/maintenance/forward-sources", async (Catalog catalog, CancellationToken ct) =>
        {
            var sources = await catalog.ListForwardSourcesAsync(ct);
            return Json(new { sources, totalFiles = sources.Sum(s => s.Files), totalSize = sources.Sum(s => s.Size) });
        });
    }

    private static IResult Json(object value) => Results.Json(value, WatchEndpoints.Json);

    private static IResult Error(int statusCode, string detail) =>
        Results.Json(new { detail }, WatchEndpoints.Json, statusCode: statusCode);
}
