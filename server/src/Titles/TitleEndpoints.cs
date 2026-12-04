using Cinegram.Library;
using Cinegram.Watch;

namespace Cinegram.Titles;

/// <summary>
/// The title page's API: <c>GET /titles/{movie|tv}/{tmdbId}</c> returns the <see cref="TitleInfo"/>,
/// and <c>POST /titles/{movie|tv}/{tmdbId}/uploaded</c> takes the title's Jellyfin files and says
/// which already have a copy on Telegram, or a file of the same size under another name, and which
/// catalogue collection each pairs with. <c>GET /titles/{movie|tv}/{tmdbId}/relink</c> shows which
/// collections a relink would point back at their Jellyfin file on disk, and <c>POST</c> applies it.
/// </summary>
public static class TitleEndpoints
{
    public const int MaxFilesPerCheck = 5000;

    private static readonly string[] MediaTypes = ["movie", "tv"];

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/titles/{mediaType}/{tmdbId:int}", async (string mediaType, int tmdbId, TitleInfoReader reader,
            CancellationToken ct) =>
        {
            if (!MediaTypes.Contains(mediaType)) return Error(404, "media type must be movie or tv");

            try
            {
                return await reader.GetAsync(mediaType, tmdbId, ct) is { } info
                    ? Results.Json(info, WatchEndpoints.Json)
                    : Error(404, $"TMDB {mediaType} {tmdbId} not found");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                       && !ct.IsCancellationRequested)
            {
                return Error(502, $"TMDB did not answer: {ex.Message}");
            }
        });

        app.MapPost("/titles/{mediaType}/{tmdbId:int}/uploaded", async (string mediaType, int tmdbId,
            List<UploadedFileQuery>? files, Catalog catalog, TitleFileLinks links, CancellationToken ct) =>
        {
            if (!MediaTypes.Contains(mediaType)) return Error(404, "media type must be movie or tv");
            if (files is null) return Error(422, "a list of files is required");
            if (files.Count > MaxFilesPerCheck) return Error(422, $"at most {MaxFilesPerCheck} files per request");
            if (files.Any(f => string.IsNullOrWhiteSpace(f.Name))) return Error(422, "every file needs a name");

            var stored = await catalog.FilesOfTitleAsync(mediaType, tmdbId, ct);
            var checks = new List<JellyfinFileCheck>(files.Count);
            foreach (var file in files)
                checks.Add(new JellyfinFileCheck(file.Name!,
                    new TitleFile(links.Translate(file.Path), file.Size, file.Season, file.Episode),
                    await IsUploadedAsync(catalog, mediaType, tmdbId, file.Name!, file.Size, ct),
                    file.Size is { } size && stored.Any(f => f.Filesize == size && f.Filename != file.Name)));

            var pairings = TitleFilePairing.Pair(mediaType == "tv", checks, await links.CollectionsAsync(mediaType, tmdbId, ct));
            return Results.Json(checks.Select((c, i) => new UploadedFileCheck(c.Name, c.File.Size, c.Uploaded, c.SizeMatch,
                pairings[i].CollectionId, pairings[i].Match)), WatchEndpoints.Json);
        });

        app.MapGet("/titles/{mediaType}/{tmdbId:int}/relink", (string mediaType, int tmdbId, TitleFileLinks links,
            CancellationToken ct) => RelinkAsync(mediaType, tmdbId, apply: false, links, ct));

        app.MapPost("/titles/{mediaType}/{tmdbId:int}/relink", (string mediaType, int tmdbId, TitleFileLinks links,
            CancellationToken ct) => RelinkAsync(mediaType, tmdbId, apply: true, links, ct));
    }

    private static async Task<IResult> RelinkAsync(string mediaType, int tmdbId, bool apply, TitleFileLinks links,
        CancellationToken ct)
    {
        if (!MediaTypes.Contains(mediaType)) return Error(404, "media type must be movie or tv");
        try
        {
            return await links.RelinkAsync(mediaType, tmdbId, apply, ct) is { } plan
                ? Results.Json(plan, WatchEndpoints.Json)
                : Error(404, $"Jellyfin has no {mediaType} with TMDB id {tmdbId}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                   && !ct.IsCancellationRequested)
        {
            return Error(502, $"Jellyfin did not answer: {ex.Message}");
        }
    }

    /// <summary>
    /// The rule uploads use to skip a file: the same name and size under the same TMDB title, or the
    /// first 7z volume of a file that was split because it was too large.
    /// </summary>
    public static async Task<bool> IsUploadedAsync(Catalog catalog, string mediaType, int tmdbId, string name, long? size,
        CancellationToken ct = default)
    {
        var firstVolume = Path.GetFileNameWithoutExtension(name) + ".zip.001";
        return await catalog.HasUploadedFileAsync(mediaType, tmdbId, name, size, ct)
               || await catalog.HasUploadedFileAsync(mediaType, tmdbId, firstVolume, filesize: null, ct);
    }

    private static IResult Error(int statusCode, string detail) =>
        Results.Json(new { detail }, WatchEndpoints.Json, statusCode: statusCode);
}
