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
using Cinegram.Health;
using Cinegram.Jellyfin;
using Cinegram.Tests.Data;

namespace Cinegram.Tests.Health;

public class StatusEndpointsTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-status-test-").FullName;
    private IDbContextFactory<CinegramDb> _db = null!;
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private int _nextMessageId = 7000;

    public async Task InitializeAsync()
    {
        var path = Path.Combine(_dir, "database.db");
        CinegramDbTests.CreateBackendDatabase(path, Baseline.LegacyAlembicRevision);

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDbContextFactory<CinegramDb>(o => o.UseSqlite(CinegramDb.ConnectionString(path)));
        builder.Services.AddSingleton(new JellyfinStatusCheck(new JellyfinSettings(null, null, [])));
        builder.Services.AddSingleton<SystemStatus>();
        _app = builder.Build();
        StatusEndpoints.Map(_app);
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address) };
        _db = _app.Services.GetRequiredService<IDbContextFactory<CinegramDb>>();
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private async Task<T> Add<T>(T entity) where T : class
    {
        await using var db = await _db.CreateDbContextAsync();
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    private async Task<Collection> Orphan() => await Add(new Collection
    {
        Name = "Unknown.mkv",
        Files = [new TelegramFile { MessageId = _nextMessageId++, Filename = "Unknown.mkv", Filesize = 1024 }],
    });

    private async Task<JsonElement> Status()
    {
        var response = await _http.GetAsync("/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static int[] Queue(JsonElement queue) =>
    [
        queue.GetProperty("running").GetInt32(),
        queue.GetProperty("queued").GetInt32(),
        queue.GetProperty("failed").GetInt32(),
    ];

    [Fact]
    public async Task Status_OnAnEmptyDatabase_CountsNothing()
    {
        var status = await Status();

        Assert.Equal(0, status.GetProperty("watched_pending").GetInt32());
        Assert.Equal([0, 0, 0], Queue(status.GetProperty("downloads")));
        Assert.Equal([0, 0, 0], Queue(status.GetProperty("uploads")));
        Assert.Equal(0, status.GetProperty("orphans").GetInt32());
    }

    [Fact]
    public async Task Status_CountsEachQueueByStateAndLeavesCompletedOut()
    {
        var collection = await Orphan();
        foreach (var state in new[] { "pending", "pending", "downloading", "failed", "completed" })
            await Add(new DownloadTask { CollectionId = collection.Id, Status = state });
        foreach (var state in new[] { "pending", "uploading", "uploading", "failed", "failed", "completed" })
            await Add(new UploadTask { JellyfinId = Guid.NewGuid().ToString(), MediaType = "movie", Path = "/m.mkv", Title = "M", Status = state });

        var status = await Status();

        Assert.Equal([1, 2, 1], Queue(status.GetProperty("downloads")));
        Assert.Equal([2, 1, 2], Queue(status.GetProperty("uploads")));
    }

    [Fact]
    public async Task Status_CountsWatchedFilesTheDownloadsPageListsAsPending()
    {
        var i = 0;
        foreach (var state in new[] { "pending", "notified", "confirmed", "corrected", "moved", "removed", "error" })
            await Add(new WatchedFile { Path = $"/downloads/{i}.mkv", Filename = $"{i++}.mkv", Status = state });

        var status = await Status();

        Assert.Equal(4, status.GetProperty("watched_pending").GetInt32());
    }

    [Fact]
    public async Task Status_CountsCollectionsLinkedToNothingAsOrphans()
    {
        await Orphan();
        await Orphan();
        var movie = await Add(new Movie { TmdbId = 635302, Title = "Mugen Train", ReleaseYear = 2020 });
        await Add(new Collection { MovieId = movie.Id, Name = "Mugen.Train.mkv" });

        var status = await Status();

        Assert.Equal(2, status.GetProperty("orphans").GetInt32());
    }

    [Fact]
    public async Task Status_WithoutJellyfinSettings_SaysItIsNotConfigured()
    {
        var jellyfin = (await Status()).GetProperty("jellyfin");

        Assert.False(jellyfin.GetProperty("configured").GetBoolean());
        Assert.False(jellyfin.GetProperty("reachable").GetBoolean());
        Assert.False(jellyfin.GetProperty("authenticated").GetBoolean());
        Assert.Equal(JellyfinConnection.NotConfigured.Error, jellyfin.GetProperty("error").GetString());
    }
}
