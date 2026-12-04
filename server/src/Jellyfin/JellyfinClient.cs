using System.Net.Http.Json;
using System.Text.Json;
using Cinegram.Data;
using Cinegram.Infrastructure;

namespace Cinegram.Jellyfin;

/// <summary>
/// Minimal Jellyfin API client built on a plain HttpClient: the handful of endpoints Cinegram
/// needs do not justify pulling in a generated SDK the way the web frontend does.
/// </summary>
public class JellyfinClient : IJellyfinClient, IDisposable
{
    private const string SeriesQuery = "Items?recursive=true&includeItemTypes=Series&fields=Path,ProviderIds";

    private const string EpisodesQuery =
        "Items?recursive=true&includeItemTypes=Episode&enableImages=false&enableUserData=false&fields=";

    private readonly HttpClient _http;
    private readonly JsonSerializerOptions _jsonOptions;

    public JellyfinClient(string baseUrl, string token, TimeSpan? timeout = null, HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = new Uri($"{baseUrl.TrimEnd('/')}/");
        _http.DefaultRequestHeaders.Authorization = JellyfinAuthorization.Header(token);
        _http.Timeout = timeout ?? TimeSpan.FromSeconds(30);

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
    }

    public void Dispose() => _http.Dispose();

    public async Task<IReadOnlyList<JellyfinItem>> GetSeriesAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(SeriesQuery, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("Items", out var items) ||
            items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return items.EnumerateArray().Select(ToItem).Where(item => item is not null).ToList()!;
    }

    public async Task<IReadOnlyList<JellyfinEpisode>> GetEpisodesAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(EpisodesQuery, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("Items", out var items) ||
            items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return items.EnumerateArray().Select(ToEpisode).Where(episode => episode is not null).ToList()!;
    }

    public async Task<JsonElement?> SearchSeriesByTmdbIdAsync(
        int tmdbId, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            SearchInfo = new { ProviderIds = new Dictionary<string, string> { ["Tmdb"] = tmdbId.ToString() } },
            IncludeDisabledProviders = true
        };

        using var response = await _http.PostAsJsonAsync("Items/RemoteSearch/Series", payload, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (document.RootElement.ValueKind != JsonValueKind.Array) return null;

        foreach (var result in document.RootElement.EnumerateArray())
            return result.Clone();

        return null;
    }

    public async Task ApplyRemoteSearchAsync(
        string itemId, JsonElement result, CancellationToken cancellationToken = default)
    {
        using var response = await _http.PostAsJsonAsync(
            $"Items/RemoteSearch/Apply/{itemId}?replaceAllImages=false", result, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Asks Jellyfin for its system information, which needs a valid token, and reports whether it
    /// answered and accepted the token. Never throws for a network failure or a timeout.
    /// </summary>
    public async Task<JellyfinConnection> CheckConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _http.GetAsync("System/Info", HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (response.IsSuccessStatusCode)
                return new JellyfinConnection(true, true, true, null);

            var code = (int)response.StatusCode;
            var error = code is 401 or 403
                ? $"Jellyfin rejected the token ({code})"
                : $"Jellyfin answered {code}";
            return new JellyfinConnection(true, true, false, error);
        }
        catch (HttpRequestException ex)
        {
            return new JellyfinConnection(true, false, false, $"Jellyfin unreachable: {ex.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new JellyfinConnection(true, false, false, "Jellyfin did not answer in time");
        }
    }

    /// <summary>
    /// Reads the movie and show libraries Jellyfin knows about, one entry per configured folder.
    /// Libraries of any other kind (music, photos, ...) are left out: Cinegram never reads from
    /// them, so their paths not resolving here is not a misconfiguration.
    /// </summary>
    public async Task<IReadOnlyList<LibraryLocation>> GetLibraryLocationsAsync(
        CancellationToken cancellationToken = default)
    {
        var folders = await _http.GetFromJsonAsync<List<VirtualFolder>>(
            "Library/VirtualFolders", _jsonOptions, cancellationToken) ?? [];

        var locations = new List<LibraryLocation>();

        foreach (var folder in folders)
        {
            var kind = KindOf(folder.CollectionType);
            if (kind is null) continue;

            foreach (var path in folder.Locations ?? [])
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                locations.Add(new LibraryLocation(folder.Name ?? "unnamed", kind.Value, path));
            }
        }

        return locations;
    }

    private static LibraryKind? KindOf(string? collectionType) => collectionType?.ToLowerInvariant() switch
    {
        "movies" => LibraryKind.Movies,
        "tvshows" => LibraryKind.Shows,
        _ => null
    };

    private static JellyfinItem? ToItem(JsonElement element)
    {
        if (!element.TryGetProperty("Id", out var id) || id.ValueKind != JsonValueKind.String) return null;

        var path = element.TryGetProperty("Path", out var pathElement) && pathElement.ValueKind == JsonValueKind.String
            ? pathElement.GetString()!
            : "";

        var name = element.TryGetProperty("Name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
            ? nameElement.GetString()!
            : "";

        var providerIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (element.TryGetProperty("ProviderIds", out var ids) && ids.ValueKind == JsonValueKind.Object)
        {
            foreach (var provider in ids.EnumerateObject())
            {
                if (provider.Value.ValueKind == JsonValueKind.String)
                    providerIds[provider.Name] = provider.Value.GetString()!;
            }
        }

        return new JellyfinItem(id.GetString()!, name, path, providerIds);
    }

    private static JellyfinEpisode? ToEpisode(JsonElement element)
    {
        if (!element.TryGetProperty("SeriesId", out var seriesId) || seriesId.ValueKind != JsonValueKind.String)
            return null;

        var isVirtual = element.TryGetProperty("LocationType", out var location) &&
                        location.ValueKind == JsonValueKind.String &&
                        location.GetString() == "Virtual";

        return new JellyfinEpisode(seriesId.GetString()!, Number(element, "ParentIndexNumber"),
            Number(element, "IndexNumber"), isVirtual);
    }

    private static int? Number(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out var number)
            ? number
            : null;

    private sealed class VirtualFolder
    {
        public string? Name { get; set; }
        public string? CollectionType { get; set; }
        public List<string>? Locations { get; set; }
    }
}
