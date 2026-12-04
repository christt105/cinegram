using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cinegram.Data.Migrations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using Cinegram.Data;
using Cinegram.Jellyfin;
using Cinegram.Library;
using Cinegram.Tests.Data;

namespace Cinegram.Tests.Library;

public class CoverageEndpointsTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-coverage-test-").FullName;
    private readonly List<WebApplication> _apps = [];

    private sealed class FakeJellyfin(IReadOnlyList<JellyfinItem> series, IReadOnlyList<JellyfinEpisode> episodes)
        : IJellyfinClient
    {
        public Task<IReadOnlyList<JellyfinItem>> GetSeriesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(series);

        public Task<IReadOnlyList<JellyfinEpisode>> GetEpisodesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(episodes);

        public Task<JsonElement?> SearchSeriesByTmdbIdAsync(int tmdbId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ApplyRemoteSearchAsync(string itemId, JsonElement result, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var app in _apps) await app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private async Task<(HttpClient Http, IDbContextFactory<CinegramDb> Db)> Start(IJellyfinClient? jellyfin)
    {
        var path = Path.Combine(_dir, $"database-{_apps.Count}.db");
        CinegramDbTests.CreateBackendDatabase(path, Baseline.LegacyAlembicRevision);

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDbContextFactory<CinegramDb>(o => o.UseSqlite(CinegramDb.ConnectionString(path)));
        builder.Services.AddSingleton(sp =>
            new Catalog(sp.GetRequiredService<IDbContextFactory<CinegramDb>>(), null!));
        builder.Services.AddSingleton(sp => new CoverageReport(sp.GetRequiredService<Catalog>(), jellyfin));
        var app = builder.Build();
        _apps.Add(app);
        CoverageEndpoints.Map(app);
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (new HttpClient { BaseAddress = new Uri(address) }, app.Services.GetRequiredService<IDbContextFactory<CinegramDb>>());
    }

    [Fact]
    public async Task Reports_each_series_with_its_catalogue_id_counts_and_missing_codes()
    {
        var jellyfin = new FakeJellyfin(
            [new JellyfinItem("jf1", "Vis a vis", "/media/Vis a vis", new Dictionary<string, string> { ["Tmdb"] = "70785" })],
            [new("jf1", 1, 1, false), new("jf1", 1, 2, false), new("jf1", 2, 1, false), new("jf1", 2, 2, true)]);
        var (http, dbFactory) = await Start(jellyfin);

        int seriesId;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var series = new Series
            {
                TmdbId = 70785,
                ManualTitle = "Vis a vis",
                Seasons =
                [
                    new Season
                    {
                        SeasonNumber = 1,
                        Episodes =
                        [
                            new Episode
                            {
                                EpisodeNumber = 1,
                                Collections = [new Collection { Name = "S01E01", Files = [new TelegramFile { MessageId = 1, Filename = "a.mkv", Filesize = 5 }] }],
                            },
                        ],
                    },
                ],
            };
            db.Add(series);
            await db.SaveChangesAsync();
            seriesId = series.Id;
        }

        var body = await http.GetFromJsonAsync<JsonElement>("/coverage/series");

        var entry = Assert.Single(body.EnumerateArray());
        Assert.Equal("jf1", entry.GetProperty("jellyfin_id").GetString());
        Assert.Equal(70785, entry.GetProperty("tmdb_id").GetInt32());
        Assert.Equal(seriesId, entry.GetProperty("series_id").GetInt32());
        Assert.Equal(3, entry.GetProperty("episodes_total").GetInt32());
        Assert.Equal(1, entry.GetProperty("episodes_backed").GetInt32());
        Assert.Equal(["S01E02", "S02E01"], entry.GetProperty("missing").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task Answers_503_when_jellyfin_is_not_configured()
    {
        var (http, _) = await Start(null);

        var response = await http.GetAsync("/coverage/series");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
