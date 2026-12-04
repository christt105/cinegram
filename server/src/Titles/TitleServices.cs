using Microsoft.EntityFrameworkCore;
using Cinegram.Data;
using Cinegram.Jellyfin;
using Cinegram.Tmdb;

namespace Cinegram.Titles;

/// <summary>The services behind <see cref="TitleEndpoints"/>. Without Jellyfin settings every title
/// comes from TMDB.</summary>
public static class TitleServices
{
    public static IServiceCollection AddTitles(this IServiceCollection services, JellyfinSettings jellyfin)
    {
        if (jellyfin is { Url: { } url, Token: { } token })
            services.AddSingleton(_ => new JellyfinTitleClient(url, token));
        services.AddSingleton(sp => new TmdbTitleClient(sp.GetRequiredService<TmdbSettings>()));
        services.AddSingleton(sp => new JellyfinMovieDirectory(sp.GetService<JellyfinTitleClient>()));
        services.AddSingleton(sp => new TitleInfoReader(
            sp.GetService<JellyfinTitleClient>(),
            sp.GetRequiredService<JellyfinSeriesDirectory>(),
            sp.GetRequiredService<JellyfinMovieDirectory>(),
            sp.GetRequiredService<TmdbTitleClient>(),
            sp.GetRequiredService<IDbContextFactory<CinegramDb>>()));
        services.AddSingleton(sp => new TitleFileLinks(
            sp.GetRequiredService<IDbContextFactory<CinegramDb>>(),
            sp.GetService<JellyfinTitleClient>(),
            sp.GetRequiredService<JellyfinSeriesDirectory>(),
            sp.GetRequiredService<JellyfinMovieDirectory>(),
            jellyfin.PathMappings));
        return services;
    }
}
