using Cinegram.Watch;

namespace Cinegram.Library;

/// <summary><c>GET /coverage/series</c>: the <see cref="SeriesCoverage"/> of every Jellyfin series.</summary>
public static class CoverageEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/coverage/series", async (CoverageReport report, CancellationToken ct) =>
        {
            try
            {
                return await report.ReadSeriesAsync(ct) is { } coverage
                    ? Results.Json(coverage, WatchEndpoints.Json)
                    : Error(503, "Jellyfin is not configured");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                return Error(502, $"Jellyfin did not answer: {ex.Message}");
            }
        });
    }

    private static IResult Error(int statusCode, string detail) =>
        Results.Json(new { detail }, WatchEndpoints.Json, statusCode: statusCode);
}
