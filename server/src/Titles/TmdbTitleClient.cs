using System.Net;
using System.Text.Json;
using Cinegram.Tmdb;

namespace Cinegram.Titles;

/// <summary>
/// The TMDB details of a movie or series with its credits and age ratings in one request
/// (<c>append_to_response</c>), in the configured content language.
/// </summary>
public sealed class TmdbTitleClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly TmdbSettings _settings;

    public TmdbTitleClient(TmdbSettings settings, HttpMessageHandler? handler = null)
    {
        _settings = settings;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.BaseAddress = new Uri("https://api.themoviedb.org/3/");
        _http.Timeout = TimeSpan.FromSeconds(15);
    }

    public string Language => _settings.Language;

    public void Dispose() => _http.Dispose();

    /// <summary>Null when TMDB doesn't know the id. Throws when TMDB can't be reached or fails.</summary>
    public async Task<JsonElement?> GetDetailsAsync(string mediaType, int tmdbId, CancellationToken ct = default)
    {
        var ratings = mediaType == "movie" ? "release_dates" : "content_ratings";
        var query = $"api_key={WebUtility.UrlEncode(_settings.ApiKey)}&language={WebUtility.UrlEncode(_settings.Language)}" +
                    $"&append_to_response=credits,{ratings}";
        using var response = await _http.GetAsync($"{mediaType}/{tmdbId}?{query}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return document.RootElement.Clone();
    }
}
