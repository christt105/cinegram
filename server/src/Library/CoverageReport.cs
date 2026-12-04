using Cinegram.Jellyfin;

namespace Cinegram.Library;

/// <summary>
/// Reads the Jellyfin series and episodes and the catalogue and measures their
/// <see cref="SeriesCoverage"/>. Null when Jellyfin is not configured.
/// </summary>
public class CoverageReport(Catalog catalog, IJellyfinClient? jellyfin = null)
{
    public async Task<List<SeriesCoverage>?> ReadSeriesAsync(CancellationToken ct = default)
    {
        if (jellyfin is null) return null;

        var series = jellyfin.GetSeriesAsync(ct);
        var episodes = jellyfin.GetEpisodesAsync(ct);
        var catalogue = await catalog.ListSeriesAsync(ct);

        return SeriesCoverageRules.Compute(await series, await episodes, catalogue);
    }
}
