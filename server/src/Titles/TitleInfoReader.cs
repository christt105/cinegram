using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Infrastructure;
using Cinegram.Jellyfin;

namespace Cinegram.Titles;

/// <summary>
/// Builds the <see cref="TitleInfo"/> of a movie or series: from Jellyfin when an item there has
/// the TMDB id (found through the cached movie and series lists), else from TMDB. Jellyfin details
/// are cached for <see cref="JellyfinCacheFor"/> and TMDB details for <see cref="TmdbCacheFor"/>,
/// <see cref="CacheCapacity"/> titles each. The catalogue ids are read on every call, and a
/// catalogue title without an overview gets the one the info brought.
/// </summary>
public sealed class TitleInfoReader(
    JellyfinTitleClient? jellyfin,
    JellyfinSeriesDirectory seriesDirectory,
    JellyfinMovieDirectory movieDirectory,
    TmdbTitleClient tmdb,
    IDbContextFactory<CinegramDb> dbFactory,
    Func<DateTimeOffset>? now = null)
{
    public static readonly TimeSpan JellyfinCacheFor = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan TmdbCacheFor = TimeSpan.FromHours(24);

    public const int CacheCapacity = 500;

    private readonly TitleCache<(string, string), TitleInfo?> _jellyfinCache = new(JellyfinCacheFor, CacheCapacity, now);
    private readonly TitleCache<(string, int), TitleInfo?> _tmdbCache = new(TmdbCacheFor, CacheCapacity, now);

    /// <summary>Null when neither Jellyfin nor TMDB knows the title. Throws when the title is not in
    /// Jellyfin and TMDB can't be reached.</summary>
    public async Task<TitleInfo?> GetAsync(string mediaType, int tmdbId, CancellationToken ct = default)
    {
        var info = await FromJellyfinAsync(mediaType, tmdbId, ct)
                   ?? await _tmdbCache.GetAsync((mediaType, tmdbId), async () =>
                       await tmdb.GetDetailsAsync(mediaType, tmdbId) is { } details
                           ? TmdbTitleMapper.Map(details, mediaType, tmdbId, tmdb.Language)
                           : null);
        if (info is null) return null;

        return await LinkCatalogueAsync(info, ct);
    }

    private async Task<TitleInfo?> FromJellyfinAsync(string mediaType, int tmdbId, CancellationToken ct)
    {
        if (jellyfin is null) return null;

        var items = mediaType == "movie" ? await movieDirectory.GetAsync(ct) : await seriesDirectory.GetAsync(ct);
        var tmdbText = tmdbId.ToString(CultureInfo.InvariantCulture);
        if (items.FirstOrDefault(i => i.TmdbId == tmdbText) is not { } item) return null;

        try
        {
            return await _jellyfinCache.GetAsync((mediaType, item.Id), async () =>
            {
                if (await jellyfin.GetItemAsync(item.Id) is not { } details) return null;
                var children = mediaType == "movie" ? null : (JsonElement?)await jellyfin.GetSeriesChildrenAsync(item.Id);
                return JellyfinTitleMapper.Map(details, mediaType, tmdbId, children);
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            Log.Error($"[Titles] Jellyfin details failed for {mediaType} {tmdbId}, using TMDB: {ex.Message}");
            return null;
        }
    }

    private async Task<TitleInfo> LinkCatalogueAsync(TitleInfo info, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (info.MediaType == "movie")
        {
            var movie = await db.Movies.AsNoTracking().Where(m => m.TmdbId == info.TmdbId).OrderBy(m => m.Id)
                .Select(m => new { m.Id, m.Overview }).FirstOrDefaultAsync(ct);
            if (movie is null) return info;
            if (movie.Overview is null && info.Overview is { } overview)
                await db.Movies.Where(m => m.Id == movie.Id && m.Overview == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.Overview, overview), ct);
            return info with { MovieId = movie.Id };
        }

        var series = await db.Series.AsNoTracking().Where(s => s.TmdbId == info.TmdbId).OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.Overview }).FirstOrDefaultAsync(ct);
        if (series is null) return info;
        if (series.Overview is null && info.Overview is { } seriesOverview)
            await db.Series.Where(s => s.Id == series.Id && s.Overview == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Overview, seriesOverview), ct);
        return info with { SeriesId = series.Id };
    }
}
