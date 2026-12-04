using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Infrastructure;
using Cinegram.Tmdb;

namespace Cinegram.Library;

/// <summary>
/// Links collections to the movie or series episode they hold, creating the movie, series, season
/// and episode rows on the way. A collection is identified by the name of its first file (its own
/// name when it has none). Identifying one collection also links the unidentified collections
/// whose file name parses to the same title and year.
/// </summary>
public class CatalogIdentifier(IDbContextFactory<CinegramDb> dbFactory, ITmdbLookup tmdb)
{
    /// <summary>
    /// With no <see cref="TmdbId"/> the title is guessed from the file name, trying the library
    /// first. An explicit <see cref="MediaType"/> ("movie", or "tv" or "series") is taken as given;
    /// otherwise the one the name suggests is only tried first. <see cref="Season"/> and
    /// <see cref="Episode"/> override the numbers read from the name.
    /// </summary>
    public sealed record Request(int? TmdbId = null, string? MediaType = null, int? Season = null, int? Episode = null);

    /// <summary><see cref="LookupFailed"/> means TMDB could not be asked; nothing was changed.</summary>
    public enum IdentifyResult { Linked, CollectionNotFound, NoMatch, LookupFailed }

    public enum ReidentifyError { None, NotFound, TmdbNotFound, TmdbUnavailable }

    public sealed record ReidentifyOutcome(ReidentifyError Error, string? Title = null);

    public enum CreateError { None, InvalidMediaType, TmdbNotFound, TmdbUnavailable }

    public sealed record CreateOutcome(CreateError Error, string? Type = null, int Id = 0);

    /// <summary>A collection already linked to a movie or episode is left alone unless a TMDB id
    /// is given.</summary>
    public async Task<IdentifyResult> IdentifyAsync(int collectionId, Request request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var collection = await db.Collections.FindAsync([collectionId], ct);
        if (collection is null) return IdentifyResult.CollectionNotFound;
        if (request.TmdbId is null && (collection.MovieId is not null || collection.EpisodeId is not null))
            return IdentifyResult.Linked;

        return await IdentifyAsync(db, collection, request, ct);
    }

    /// <summary>Moves the collection to what it resolves to now. The title is resolved before
    /// anything changes, and relinking and pruning what it leaves empty happen in one
    /// transaction, so a failed lookup keeps the collection and its title as they were.</summary>
    public async Task<IdentifyResult> ReidentifyAsync(int collectionId, Request request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var collection = await db.Collections.FindAsync([collectionId], ct);
        if (collection is null) return IdentifyResult.CollectionNotFound;

        return await IdentifyAsync(db, collection, request, ct);
    }

    /// <summary>Points the movie at another TMDB title. When the library already has that title,
    /// the collections move there and this movie is deleted.</summary>
    public async Task<ReidentifyOutcome> ReidentifyMovieAsync(int movieId, int tmdbId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var movie = await db.Movies.FindAsync([movieId], ct);
        if (movie is null) return new(ReidentifyError.NotFound);

        TmdbTitle? title;
        try
        {
            title = await tmdb.GetAsync("movie", tmdbId, ct);
        }
        catch (HttpRequestException ex)
        {
            Log.Error($"[Catalog] TMDB lookup failed re-identifying movie {movieId}", ex);
            return new(ReidentifyError.TmdbUnavailable);
        }
        if (title is null) return new(ReidentifyError.TmdbNotFound);

        var collections = await db.Collections.Where(c => c.MovieId == movieId).OrderBy(c => c.Id).ToListAsync(ct);
        var target = await db.Movies.OrderBy(m => m.Id).FirstOrDefaultAsync(m => m.TmdbId == tmdbId && m.Id != movieId, ct);
        if (target is not null)
        {
            foreach (var collection in collections) collection.MovieId = target.Id;
            await db.SaveChangesAsync(ct);
            await db.Movies.Where(m => m.Id == movieId).ExecuteDeleteAsync(ct);
        }
        else
        {
            target = movie;
            movie.TmdbId = tmdbId;
            movie.Title = title.Title ?? title.OriginalTitle;
            movie.PosterPath = title.PosterPath;
            movie.Overview = title.Overview;
            movie.ReleaseYear = title.Year;
            await db.SaveChangesAsync(ct);
        }

        foreach (var collection in collections)
            await PropagateAsync(db, collection, target, null, ct);
        await Catalog.PruneOrphanedMediaAsync(db, ct);
        return new(ReidentifyError.None, target.Title);
    }

    /// <summary>Points the series at another TMDB title, keeping each collection's season and
    /// episode. When the library already has that title, the collections move there and this
    /// series is deleted.</summary>
    public async Task<ReidentifyOutcome> ReidentifySeriesAsync(int seriesId, int tmdbId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var series = await db.Series
            .Include(s => s.Seasons).ThenInclude(se => se.Collections)
            .Include(s => s.Seasons).ThenInclude(se => se.Episodes).ThenInclude(e => e.Collections)
            .FirstOrDefaultAsync(s => s.Id == seriesId, ct);
        if (series is null) return new(ReidentifyError.NotFound);

        TmdbTitle? title;
        try
        {
            title = await tmdb.GetAsync("tv", tmdbId, ct);
        }
        catch (HttpRequestException ex)
        {
            Log.Error($"[Catalog] TMDB lookup failed re-identifying series {seriesId}", ex);
            return new(ReidentifyError.TmdbUnavailable);
        }
        if (title is null) return new(ReidentifyError.TmdbNotFound);

        var collections = series.Seasons
            .SelectMany(se => se.Collections.Select(c => (Collection: c, Season: se.SeasonNumber, Episode: (int?)null))
                .Concat(se.Episodes.SelectMany(e => e.Collections.Select(c => (Collection: c, Season: se.SeasonNumber, Episode: (int?)e.EpisodeNumber)))))
            .ToList();

        var target = await db.Series.OrderBy(s => s.Id).FirstOrDefaultAsync(s => s.TmdbId == tmdbId && s.Id != seriesId, ct);
        if (target is not null)
        {
            foreach (var (collection, season, episode) in collections)
                await LinkEpisodeAsync(db, collection, target.Id, season, episode, ct);
            await db.SaveChangesAsync(ct);

            var seasonIds = series.Seasons.Select(se => se.Id).ToList();
            await db.Episodes.Where(e => seasonIds.Contains(e.SeasonId)).ExecuteDeleteAsync(ct);
            await db.Seasons.Where(se => seasonIds.Contains(se.Id)).ExecuteDeleteAsync(ct);
            await db.Series.Where(s => s.Id == seriesId).ExecuteDeleteAsync(ct);
        }
        else
        {
            target = series;
            series.TmdbId = tmdbId;
            series.ManualTitle = title.Name ?? title.OriginalName;
            series.PosterPath = title.PosterPath;
            series.Overview = title.Overview;
            series.ReleaseYear = title.Year;
            if (await tmdb.GetTvdbIdAsync(tmdbId, ct) is { } tvdbId) series.TvdbId = tvdbId;
            await db.SaveChangesAsync(ct);
        }

        foreach (var (collection, _, _) in collections)
            await PropagateAsync(db, collection, target, null, ct);
        await Catalog.PruneOrphanedMediaAsync(db, ct);
        return new(ReidentifyError.None, target.ManualTitle);
    }

    /// <summary>Adds a movie or series by hand. It is kept even while it has no collections.</summary>
    public async Task<CreateOutcome> CreateManualAsync(int tmdbId, string mediaType, CancellationToken ct = default)
    {
        if (mediaType is not ("movie" or "tv")) return new(CreateError.InvalidMediaType);

        TmdbTitle? title;
        try
        {
            title = await tmdb.GetAsync(mediaType, tmdbId, ct);
        }
        catch (HttpRequestException ex)
        {
            Log.Error($"[Catalog] TMDB lookup failed adding {mediaType} {tmdbId}", ex);
            return new(CreateError.TmdbUnavailable);
        }
        if (title is null) return new(CreateError.TmdbNotFound);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (mediaType == "movie")
        {
            var movie = await GetOrCreateMovieAsync(db, title, ct);
            movie.ManuallyAdded = true;
            await db.SaveChangesAsync(ct);
            return new(CreateError.None, "movie", movie.Id);
        }

        var series = await GetOrCreateSeriesAsync(db, title, await TvdbIdToFetchAsync(db, title, ct), ct);
        series.ManuallyAdded = true;
        await db.SaveChangesAsync(ct);
        return new(CreateError.None, "series", series.Id);
    }

    private async Task<IdentifyResult> IdentifyAsync(CinegramDb db, Collection collection, Request request, CancellationToken ct)
    {
        var name = await IdentityNameAsync(db, collection, ct);
        var parsed = ReleaseNameParser.Parse(name);
        request = request with { MediaType = TmdbMediaType.Normalize(request.MediaType) };

        object? resolved;
        int? tvdbId = null;
        try
        {
            resolved = await ResolveAsync(db, parsed, name, request, ct);
            if (resolved is TmdbTitle { MediaType: "tv" } show) tvdbId = await TvdbIdToFetchAsync(db, show, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Error($"[Catalog] Failed to identify collection {collection.Id}", ex);
            return IdentifyResult.LookupFailed;
        }

        if (resolved is null)
        {
            Log.Warning($"[Catalog] No TMDB match for collection {collection.Id} ({name})");
            return IdentifyResult.NoMatch;
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var target = resolved switch
        {
            TmdbTitle { MediaType: "movie" } title => await GetOrCreateMovieAsync(db, title, ct),
            TmdbTitle title => await GetOrCreateSeriesAsync(db, title, tvdbId, ct),
            _ => resolved,
        };

        var season = request.Season is not null ? request.Season : parsed.Season;
        var episode = request.Season is not null ? request.Episode : parsed.Episode;
        await LinkAsync(db, collection, target, season, episode, ct);
        await db.SaveChangesAsync(ct);
        Log.Info($"[Catalog] Linked collection {collection.Id} ({name}) to {Describe(target)}");

        await PropagateAsync(db, collection, target, parsed, ct);
        await Catalog.PruneOrphanedMediaAsync(db, ct);
        await tx.CommitAsync(ct);
        return IdentifyResult.Linked;
    }

    /// <summary>A <see cref="Movie"/> or <see cref="Series"/> already in the library, a
    /// <see cref="TmdbTitle"/> to add, or null when nothing matches. Only reads.</summary>
    private async Task<object?> ResolveAsync(
        CinegramDb db, ParsedReleaseName parsed, string name, Request request, CancellationToken ct)
    {
        if (request.TmdbId is { } tmdbId)
        {
            return request.MediaType is { } exact
                ? await tmdb.GetAsync(exact, tmdbId, ct)
                : await tmdb.IdentifyByTmdbIdAsync(tmdbId, parsed.Type, ct);
        }

        var year = parsed.Year;
        if ((request.MediaType ?? parsed.Type) == "tv")
        {
            var series = await db.Series.OrderBy(s => s.Id)
                .FirstOrDefaultAsync(s => s.ManualTitle == parsed.CleanName
                                          && (year == null || s.ReleaseYear == null || s.ReleaseYear == year), ct);
            if (series is not null)
            {
                if (series is { TvdbId: null, TmdbId: { } seriesTmdbId })
                    series.TvdbId = await tmdb.GetTvdbIdAsync(seriesTmdbId, ct);
                return series;
            }
        }
        else
        {
            var movie = await db.Movies.OrderBy(m => m.Id)
                .FirstOrDefaultAsync(m => m.Title == parsed.CleanName
                                          && (year == null || m.ReleaseYear == null || m.ReleaseYear == year), ct);
            if (movie is not null) return movie;
        }

        return await tmdb.IdentifyByFilenameAsync(name, ct);
    }

    /// <summary>The first file's name, which keeps the whole title, or the collection's own name
    /// when it has no files.</summary>
    private static async Task<string> IdentityNameAsync(CinegramDb db, Collection collection, CancellationToken ct) =>
        await db.Files.Where(f => f.CollectionId == collection.Id).OrderBy(f => f.Id)
            .Select(f => f.Filename).FirstOrDefaultAsync(ct)
        ?? collection.Name ?? "";

    /// <summary>The TVDB id to look up for a series title, or null when the library already has
    /// it. Looked up before any transaction starts, as it calls TMDB.</summary>
    private async Task<int?> TvdbIdToFetchAsync(CinegramDb db, TmdbTitle title, CancellationToken ct)
    {
        var known = await db.Series.AnyAsync(s => s.TmdbId == title.Id && s.TvdbId != null, ct);
        return known ? null : await tmdb.GetTvdbIdAsync(title.Id, ct);
    }

    /// <summary>
    /// Links the unidentified collections whose name parses to the same title (and year, when both
    /// have one) to <paramref name="target"/>, each with its own season and episode.
    /// <paramref name="parsed"/> is the identified collection's name, parsed when null.
    /// </summary>
    private static async Task PropagateAsync(
        CinegramDb db, Collection identified, object target, ParsedReleaseName? parsed, CancellationToken ct)
    {
        parsed ??= ReleaseNameParser.Parse(await IdentityNameAsync(db, identified, ct));
        var unidentified = await db.Collections
            .Where(c => c.Id != identified.Id && c.MovieId == null && c.SeasonId == null && c.EpisodeId == null)
            .OrderBy(c => c.Id)
            .Select(c => new { Collection = c, File = c.Files.OrderBy(f => f.Id).Select(f => f.Filename).FirstOrDefault() })
            .ToListAsync(ct);

        foreach (var (sibling, file) in unidentified.Select(u => (u.Collection, u.File)))
        {
            var own = ReleaseNameParser.Parse(file ?? sibling.Name ?? "");
            if (own.CleanName != parsed.CleanName) continue;
            if (own.Year is not null && parsed.Year is not null && own.Year != parsed.Year) continue;

            await LinkAsync(db, sibling, target, own.Season, own.Episode, ct);
            Log.Info($"[Catalog] Propagated '{parsed.CleanName}' to collection {sibling.Id} ({sibling.Name})");
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A series collection without a season number goes to season 1 as a season pack.</summary>
    private static async Task LinkAsync(
        CinegramDb db, Collection collection, object target, int? season, int? episode, CancellationToken ct)
    {
        if (target is Movie movie)
        {
            collection.MovieId = movie.Id;
            collection.SeasonId = null;
            collection.EpisodeId = null;
            return;
        }

        var series = (Series)target;
        collection.MovieId = null;
        await LinkEpisodeAsync(db, collection, series.Id, season ?? 1, season is null ? null : episode, ct);
    }

    private static async Task LinkEpisodeAsync(
        CinegramDb db, Collection collection, int seriesId, int seasonNumber, int? episodeNumber, CancellationToken ct)
    {
        var season = await Catalog.GetOrCreateSeasonAsync(db, seriesId, seasonNumber, ct);
        if (episodeNumber is { } number)
        {
            var episode = await Catalog.GetOrCreateEpisodeAsync(db, season.Id, number, ct, $"Episode {number}");
            collection.EpisodeId = episode.Id;
            collection.SeasonId = null;
        }
        else
        {
            collection.SeasonId = season.Id;
            collection.EpisodeId = null;
        }
    }

    private static async Task<Movie> GetOrCreateMovieAsync(CinegramDb db, TmdbTitle title, CancellationToken ct)
    {
        var movie = await db.Movies.OrderBy(m => m.Id).FirstOrDefaultAsync(m => m.TmdbId == title.Id, ct);
        if (movie is null)
        {
            movie = new Movie { TmdbId = title.Id, Title = title.Title ?? title.OriginalTitle };
            db.Movies.Add(movie);
        }

        movie.PosterPath ??= title.PosterPath;
        movie.Overview ??= title.Overview;
        movie.ReleaseYear ??= title.Year;
        await db.SaveChangesAsync(ct);
        return movie;
    }

    /// <summary><paramref name="tvdbId"/>, which the library naming prefers, fills it in when missing.</summary>
    private static async Task<Series> GetOrCreateSeriesAsync(CinegramDb db, TmdbTitle title, int? tvdbId, CancellationToken ct)
    {
        var series = await db.Series.OrderBy(s => s.Id).FirstOrDefaultAsync(s => s.TmdbId == title.Id, ct);
        if (series is null)
        {
            series = new Series { TmdbId = title.Id, ManualTitle = title.Name ?? title.OriginalName };
            db.Series.Add(series);
        }

        series.TvdbId ??= tvdbId;
        series.PosterPath ??= title.PosterPath;
        series.Overview ??= title.Overview;
        series.ReleaseYear ??= title.Year;
        await db.SaveChangesAsync(ct);
        return series;
    }

    private static string Describe(object target) => target switch
    {
        Movie m => $"movie {m.Id} ({m.Title})",
        Series s => $"series {s.Id} ({s.ManualTitle})",
        _ => target.ToString() ?? "",
    };
}
