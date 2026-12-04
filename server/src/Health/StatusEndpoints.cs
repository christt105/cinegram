using System.Text.Json;

namespace Cinegram.Health;

/// <summary><c>GET /status</c>: the <see cref="StatusReport"/> the web's navigation polls.</summary>
public static class StatusEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/status", async (SystemStatus status, CancellationToken ct) =>
            Results.Json(await status.ReadAsync(ct), JsonOptions));
    }
}
