using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Cinegram.Infrastructure;

namespace Cinegram.Tmdb;

/// <summary>A movie or series as TMDB returns it, in either a detail lookup or a search.</summary>
public sealed record TmdbTitle(
    int Id,
    string MediaType,
    string? Title = null,
    string? Name = null,
    string? OriginalTitle = null,
    string? OriginalName = null,
    string? ReleaseDate = null,
    string? FirstAirDate = null,
    double Popularity = 0,
    double? MatchScore = null,
    string? PosterPath = null,
    string? Overview = null)
{
    public string? DisplayTitle => (MediaType == "movie" ? Title : Name) ?? Title ?? Name;

    public int? Year
    {
        get
        {
            var date = MediaType == "movie" ? ReleaseDate : FirstAirDate;
            return date is { Length: >= 4 } && int.TryParse(date[..4], CultureInfo.InvariantCulture, out var year)
                ? year
                : null;
        }
    }
}

/// <summary>The TMDB endpoints identification needs.</summary>
public interface ITmdbApi
{
    /// <summary>Null when the id doesn't exist.</summary>
    /// <exception cref="TmdbUnavailableException">TMDB can't be reached or answers with an error.</exception>
    Task<TmdbTitle?> GetAsync(string mediaType, int id, CancellationToken ct = default);

    /// <summary><paramref name="kind"/> is movie, tv or multi; <paramref name="year"/> is ignored
    /// for multi. Throws when TMDB can't be reached.</summary>
    Task<IReadOnlyList<TmdbTitle>> SearchAsync(string kind, string query, int? year, CancellationToken ct = default);

    Task<int?> GetTvdbIdAsync(int tvId, CancellationToken ct = default);

    /// <summary>Empty when the lookup fails.</summary>
    Task<TmdbPosters> GetPostersAsync(string mediaType, int id, CancellationToken ct = default);
}

/// <summary>A search result as the web and the bot list it. <see cref="Year"/> is "Unknown"
/// without a date.</summary>
public sealed record TmdbSearchHit(int Id, string? Title, string MediaType, string Year, string? PosterPath, string? Overview)
{
    public static TmdbSearchHit From(TmdbTitle t) => new(
        t.Id,
        t.MediaType == "movie" ? t.Title : t.Name,
        t.MediaType,
        (t.MediaType == "movie" ? t.ReleaseDate : t.FirstAirDate)?.Split('-')[0] ?? "Unknown",
        t.PosterPath,
        t.Overview);
}

/// <summary>Identification of a file against TMDB, and the lookups the catalogue needs.</summary>
public interface ITmdbLookup
{
    Task<TmdbTitle?> IdentifyByFilenameAsync(string filename, CancellationToken ct = default);

    /// <summary>Tries <paramref name="mediaTypeHint"/> first, since movies and series don't share
    /// an id space, then the other kind when the first doesn't exist. A failed lookup throws
    /// instead of moving on to the other kind.</summary>
    Task<TmdbTitle?> IdentifyByTmdbIdAsync(int tmdbId, string? mediaTypeHint, CancellationToken ct = default);

    Task<int?> GetTvdbIdAsync(int tvId, CancellationToken ct = default);

    /// <summary>Exactly <paramref name="mediaType"/>, without trying the other kind. Null when the
    /// id doesn't exist; throws <see cref="TmdbUnavailableException"/> when the lookup fails.</summary>
    Task<TmdbTitle?> GetAsync(string mediaType, int tmdbId, CancellationToken ct = default);

    /// <summary>By title, or by id when <paramref name="query"/> is a number. <paramref name="kind"/>
    /// is movie, tv or multi. Throws when TMDB can't be reached.</summary>
    Task<IReadOnlyList<TmdbSearchHit>> SearchAsync(string query, string kind, CancellationToken ct = default);

    /// <summary>Empty when the lookup fails.</summary>
    Task<TmdbPosters> GetPostersAsync(string mediaType, int tmdbId, CancellationToken ct = default);
}

public class TmdbIdentifier(ITmdbApi api) : ITmdbLookup
{
    public async Task<TmdbTitle?> IdentifyByTmdbIdAsync(int tmdbId, string? mediaTypeHint, CancellationToken ct = default)
    {
        if (tmdbId <= 0) throw new ArgumentOutOfRangeException(nameof(tmdbId), "No TMDB id provided.");

        if (mediaTypeHint == "tv")
            return await api.GetAsync("tv", tmdbId, ct) ?? await api.GetAsync("movie", tmdbId, ct);

        return await api.GetAsync("movie", tmdbId, ct) ?? await api.GetAsync("tv", tmdbId, ct);
    }

    public Task<int?> GetTvdbIdAsync(int tvId, CancellationToken ct = default) => api.GetTvdbIdAsync(tvId, ct);

    public Task<TmdbTitle?> GetAsync(string mediaType, int tmdbId, CancellationToken ct = default) =>
        api.GetAsync(mediaType, tmdbId, ct);

    public Task<TmdbPosters> GetPostersAsync(string mediaType, int tmdbId, CancellationToken ct = default) =>
        api.GetPostersAsync(mediaType, tmdbId, ct);

    public async Task<IReadOnlyList<TmdbSearchHit>> SearchAsync(string query, string kind, CancellationToken ct = default)
    {
        query = query.Trim();
        if (query.Length > 0 && query.All(char.IsAsciiDigit) && int.TryParse(query, out var id))
        {
            var byId = new List<TmdbTitle?>();
            if (kind is "movie" or "multi") byId.Add(await api.GetAsync("movie", id, ct));
            if (kind is "tv" or "multi") byId.Add(await api.GetAsync("tv", id, ct));
            return byId.OfType<TmdbTitle>().Select(TmdbSearchHit.From).ToList();
        }

        return (await api.SearchAsync(kind, query, null, ct)).Select(TmdbSearchHit.From).ToList();
    }

    public async Task<TmdbTitle?> IdentifyByFilenameAsync(string filename, CancellationToken ct = default)
    {
        var parsed = ReleaseNameParser.Parse(filename);
        if (parsed.TmdbId is { } tagged and > 0)
        {
            var byId = await IdentifyByTmdbIdAsync(tagged, parsed.Type, ct);
            if (byId is not null) return byId;
        }

        var match = await SearchAndMatchAsync(parsed.CleanName, parsed.Type, parsed.Year, ct);
        if (match is not null) return match;

        var normalized = TitleMatcher.Normalize(parsed.CleanName);
        if (normalized.Length > 0 && normalized != parsed.CleanName.ToLowerInvariant())
            return await SearchAndMatchAsync(normalized, parsed.Type, parsed.Year, ct);

        return null;
    }

    /// <summary>The year goes to TMDB's own year filter rather than into the query: search is a
    /// literal text match, and a year missing from the title returns nothing at all.</summary>
    public async Task<TmdbTitle?> SearchAndMatchAsync(string query, string type, int? year, CancellationToken ct = default)
    {
        TmdbTitle? match = null;
        if (type is "movie" or "tv")
            match = TitleMatcher.BestMatch(await api.SearchAsync(type, query, year, ct), query);

        return match ?? TitleMatcher.BestMatch(await api.SearchAsync("multi", query, null, ct), query);
    }
}

/// <summary>The TMDB v3 API. A 429 or 503 is retried once, after the delay TMDB asks for (capped)
/// or <c>retryDelay</c>.</summary>
public class TmdbApi : ITmdbApi, IDisposable
{
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(10);

    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string _language;
    private readonly TimeSpan _retryDelay;
    private readonly ConcurrentDictionary<(string, int), TmdbTitle> _details = new();

    public TmdbApi(string apiKey, string language, HttpMessageHandler? handler = null, TimeSpan? retryDelay = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        _http.Timeout = TimeSpan.FromSeconds(15);
        _apiKey = apiKey;
        _language = language;
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);
    }

    public async Task<TmdbTitle?> GetAsync(string mediaType, int id, CancellationToken ct = default)
    {
        if (_details.TryGetValue((mediaType, id), out var cached)) return cached;

        using var doc = await GetJsonAsync($"{mediaType}/{id}", [("language", _language)], ct);
        if (doc is null) return null;

        var title = Parse(doc.RootElement, mediaType);
        if (title is not null) _details[(mediaType, id)] = title;
        return title;
    }

    public async Task<IReadOnlyList<TmdbTitle>> SearchAsync(string kind, string query, int? year, CancellationToken ct = default)
    {
        var parameters = new List<(string, string)> { ("query", query), ("language", _language) };
        if (year is { } y && kind == "movie") parameters.Add(("year", y.ToString(CultureInfo.InvariantCulture)));
        if (year is { } t && kind == "tv") parameters.Add(("first_air_date_year", t.ToString(CultureInfo.InvariantCulture)));

        using var doc = await GetJsonAsync($"search/{kind}", parameters, ct);
        if (doc is null || !doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            return [];

        return results.EnumerateArray()
            .Select(r => Parse(r, kind == "multi" ? null : kind))
            .OfType<TmdbTitle>()
            .ToList();
    }

    public async Task<int?> GetTvdbIdAsync(int tvId, CancellationToken ct = default)
    {
        try
        {
            using var doc = await GetJsonAsync($"tv/{tvId}/external_ids", [], ct);
            return doc is not null && doc.RootElement.TryGetProperty("tvdb_id", out var tvdb) && tvdb.ValueKind == JsonValueKind.Number
                ? tvdb.GetInt32()
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Error($"[TMDB] Error fetching TVDB id for tmdb_id={tvId}", ex);
            return null;
        }
    }

    /// <summary>Asks for the details without a language, because TMDB then lists the posters of
    /// every language instead of only the requested one.</summary>
    public async Task<TmdbPosters> GetPostersAsync(string mediaType, int id, CancellationToken ct = default)
    {
        try
        {
            using var doc = await GetJsonAsync($"{mediaType}/{id}", [("append_to_response", "images")], ct);
            return doc is null ? TmdbPosters.None : ParsePosters(doc.RootElement);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Log.Error($"[TMDB] Error fetching posters for {mediaType} {id}", ex);
            return TmdbPosters.None;
        }
    }

    /// <summary>TMDB marks a poster without text with a null language or with "xx".</summary>
    public static TmdbPosters ParsePosters(JsonElement details)
    {
        var posters = details.TryGetProperty("images", out var images)
            && images.ValueKind == JsonValueKind.Object
            && images.TryGetProperty("posters", out var list)
            && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray()
                    .Select(p => Text(p, "file_path") is { } path ? new TmdbPoster(path, Language(p, "iso_639_1")) : null)
                    .OfType<TmdbPoster>()
                    .ToList()
                : [];

        return new TmdbPosters(Language(details, "original_language"), posters);
    }

    private static string? Language(JsonElement e, string property) =>
        Text(e, property) is { } code && code != "xx" ? code : null;

    /// <summary>Null for results that are neither a movie nor a series (people, in a multi search).</summary>
    public static TmdbTitle? Parse(JsonElement e, string? mediaType)
    {
        mediaType ??= Text(e, "media_type");
        if (mediaType is not ("movie" or "tv") || !e.TryGetProperty("id", out var id)) return null;

        return new TmdbTitle(
            id.GetInt32(),
            mediaType,
            Text(e, "title"),
            Text(e, "name"),
            Text(e, "original_title"),
            Text(e, "original_name"),
            Text(e, "release_date"),
            Text(e, "first_air_date"),
            e.TryGetProperty("popularity", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : 0,
            PosterPath: Text(e, "poster_path"),
            Overview: e.TryGetProperty("overview", out var overview) && overview.ValueKind == JsonValueKind.String
                ? overview.GetString()
                : null);
    }

    private static string? Text(JsonElement e, string property) =>
        e.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    /// <summary>Null on a 404.</summary>
    /// <exception cref="TmdbUnavailableException">Any other failure.</exception>
    private async Task<JsonDocument?> GetJsonAsync(
        string path, IEnumerable<(string Key, string Value)> parameters, CancellationToken ct)
    {
        var query = string.Join("&",
            parameters.Prepend(("api_key", _apiKey)).Select(p => $"{p.Item1}={WebUtility.UrlEncode(p.Item2)}"));

        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await _http.GetAsync($"{path}?{query}", ct);
            }
            catch (HttpRequestException ex)
            {
                throw new TmdbUnavailableException($"TMDB request for {path} failed: {ex.Message}", ex, ex.StatusCode);
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new TmdbUnavailableException($"TMDB request for {path} timed out", ex);
            }

            using (response)
            {
                var status = response.StatusCode;
                if (status == HttpStatusCode.NotFound) return null;
                if (status is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable && attempt == 1)
                {
                    var delay = RetryDelay(response);
                    Log.Warning($"[TMDB] {path} answered {(int)status}, retrying in {delay.TotalSeconds:0.#} s");
                    await Task.Delay(delay, ct);
                    continue;
                }
                if (!response.IsSuccessStatusCode)
                    throw new TmdbUnavailableException($"TMDB answered {(int)status} for {path}", statusCode: status);

                try
                {
                    await using var stream = await response.Content.ReadAsStreamAsync(ct);
                    return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
                }
                catch (JsonException ex)
                {
                    throw new TmdbUnavailableException($"TMDB answered {path} with invalid JSON", ex, status);
                }
            }
        }
    }

    private TimeSpan RetryDelay(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        var asked = retryAfter?.Delta
                    ?? (retryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : (TimeSpan?)null);
        if (asked is not { } delay) return _retryDelay;
        if (delay < TimeSpan.Zero) return TimeSpan.Zero;
        return delay > MaxRetryDelay ? MaxRetryDelay : delay;
    }

    public void Dispose() => _http.Dispose();
}
