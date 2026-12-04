using System.Text.Json;
using Cinegram.Jellyfin;

namespace Cinegram.Titles;

/// <summary>
/// The Jellyfin reads the title page needs: the movie list with provider ids, to find a movie by
/// its TMDB id, and the details of one movie or series. Failures throw.
/// </summary>
public sealed class JellyfinTitleClient : IDisposable
{
    private const string MoviesQuery =
        "Items?recursive=true&includeItemTypes=Movie&fields=ProviderIds&enableImages=false&enableUserData=false";

    private const string DetailFields =
        "OriginalTitle,Genres,Taglines,People,Studios,Overview,ProviderIds";

    private readonly HttpClient _http;

    public JellyfinTitleClient(string baseUrl, string token, HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = new Uri($"{baseUrl.TrimEnd('/')}/");
        _http.DefaultRequestHeaders.Authorization = JellyfinAuthorization.Header(token);
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Every Movie item, with only its id, name and provider ids.</summary>
    public async Task<IReadOnlyList<JellyfinItem>> GetMoviesAsync(CancellationToken ct = default)
    {
        using var document = await GetJsonAsync(MoviesQuery, ct);
        return Items(document.RootElement)
            .Select(item => new JellyfinItem(
                JellyfinTitleMapper.Text(item, "Id") ?? "",
                JellyfinTitleMapper.Text(item, "Name") ?? "",
                "",
                ProviderIds(item)))
            .Where(item => item.Id.Length > 0)
            .ToList();
    }

    /// <summary>The item's BaseItemDto with the fields the title page reads. Null when Jellyfin no
    /// longer has it.</summary>
    public async Task<JsonElement?> GetItemAsync(string id, CancellationToken ct = default)
    {
        using var document = await GetJsonAsync(
            $"Items?ids={Uri.EscapeDataString(id)}&fields={DetailFields}&enableUserData=false", ct);
        return Items(document.RootElement).Select(item => (JsonElement?)item.Clone()).FirstOrDefault();
    }

    /// <summary>The seasons and episodes of a series, virtual placeholders included.</summary>
    public async Task<JsonElement> GetSeriesChildrenAsync(string seriesId, CancellationToken ct = default)
    {
        using var document = await GetJsonAsync(
            $"Items?parentId={Uri.EscapeDataString(seriesId)}&recursive=true&includeItemTypes=Season,Episode" +
            "&enableImages=false&enableUserData=false&fields=", ct);
        return document.RootElement.Clone();
    }

    private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct)
    {
        using var response = await _http.GetAsync(path, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static IEnumerable<JsonElement> Items(JsonElement root) =>
        root.TryGetProperty("Items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray()
            : [];

    private static Dictionary<string, string> ProviderIds(JsonElement item)
    {
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (item.TryGetProperty("ProviderIds", out var providers) && providers.ValueKind == JsonValueKind.Object)
            foreach (var provider in providers.EnumerateObject())
                if (provider.Value.ValueKind == JsonValueKind.String)
                    ids[provider.Name] = provider.Value.GetString()!;
        return ids;
    }
}
