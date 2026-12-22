using System.Net;
using System.Net.Http.Json;
using System.Text;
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
using Cinegram.MediaFiles;
using Cinegram.Tests.Data;
using Cinegram.Tests.Jellyfin;
using Cinegram.Transfers;
using Cinegram.Versions;

namespace Cinegram.Tests.Versions;

public class VersionEndpointsTests : IAsyncLifetime
{
    private const string HdKey = "auto|1080p|h.264/avc||";
    private const string UhdKey = "auto|4k hdr|h.265/hevc||";

    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-versions-test-").FullName;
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
        builder.Services.AddSingleton<TransferCancellation>();
        builder.Services.AddSingleton<DownloadLiveTracker>();
        builder.Services.AddSingleton<TransferTasks>();
        builder.Services.AddSingleton<SeriesVersions>();
        builder.Services.AddSingleton(new JellyfinSettings(null, null, []));
        builder.Services.AddSingleton(new LibraryPaths("/media/movies", "/media/shows", "/media/downloads"));
        builder.Services.AddSingleton(new JellyfinSeriesDirectory(new StubJellyfinClient(() => [])));
        builder.Services.AddSingleton<TransferListing>();
        _app = builder.Build();
        TransferEndpoints.Map(_app);
        VersionEndpoints.Map(_app);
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

    private TelegramFile File(long size = 100) =>
        new() { MessageId = _nextMessageId++, Filename = "episode.mkv", Filesize = size };

    /// <summary>
    /// Season 2 with ten episodes in 1080p H.264 and in 4K HDR HEVC, the 4K one missing E07 and E09,
    /// plus a season 1 with a single 720p episode.
    /// </summary>
    private async Task<(Series Series, Dictionary<(string Quality, int Episode), Collection> Collections)> Edgerunners()
    {
        var series = await Add(new Series { TmdbId = 105248, ManualTitle = "Cyberpunk: Edgerunners" });
        var first = await Add(new Season { SeriesId = series.Id, SeasonNumber = 1 });
        var pilot = await Add(new Episode { SeasonId = first.Id, EpisodeNumber = 1 });
        var collections = new Dictionary<(string, int), Collection>
        {
            [("720p", 1)] = await Add(new Collection { EpisodeId = pilot.Id, Quality = "720p", Files = [File()] }),
        };

        var season = await Add(new Season { SeriesId = series.Id, SeasonNumber = 2 });
        for (var number = 1; number <= 10; number++)
        {
            var episode = await Add(new Episode { SeasonId = season.Id, EpisodeNumber = number });
            collections[("1080p", number)] = await Add(new Collection
            {
                EpisodeId = episode.Id, Name = $"S2 - {number:00}", Quality = "1080p", Codec = "H.264/AVC", Files = [File()],
            });
            if (number is 7 or 9) continue;
            collections[("4K", number)] = await Add(new Collection
            {
                EpisodeId = episode.Id, Name = $"S2 - {number:00} [4K]", Quality = "4K HDR", Codec = "H.265/HEVC",
                Files = [File(300)],
            });
        }

        return (series, collections);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> Detail(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
    }

    private static StringContent Body(object value) =>
        new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private static List<int> Ints(JsonElement array) => array.EnumerateArray().Select(e => e.GetInt32()).ToList();

    private async Task<List<int>> QueuedCollections()
    {
        await using var db = await _db.CreateDbContextAsync();
        return await db.DownloadTasks.OrderBy(t => t.CollectionId).Select(t => t.CollectionId).ToListAsync();
    }

    private async Task<JsonElement> Season(int seriesId, int number)
    {
        var body = await Json(await _http.GetAsync($"/series/{seriesId}/versions"));
        return body.GetProperty("seasons").EnumerateArray().Single(s => s.GetProperty("season").GetInt32() == number);
    }

    [Fact]
    public async Task Versions_GroupsEachSeasonAndLeavesOutCollectionsWithoutFiles()
    {
        var (series, collections) = await Edgerunners();
        await Add(new Collection { EpisodeId = collections[("1080p", 1)].EpisodeId, Quality = "480p" });

        var season = await Season(series.Id, 2);

        Assert.Equal(Enumerable.Range(1, 10), Ints(season.GetProperty("episodes")));
        var versions = season.GetProperty("versions").EnumerateArray().ToList();
        Assert.Equal([HdKey, UhdKey], versions.Select(v => v.GetProperty("key").GetString()));
        Assert.Equal("1080p · H.264/AVC", versions[0].GetProperty("label").GetString());
        Assert.Equal("episodes", versions[0].GetProperty("kind").GetString());
        Assert.False(versions[0].GetProperty("manual").GetBoolean());
        Assert.Equal(1000, versions[0].GetProperty("size_bytes").GetInt64());
        Assert.Equal([1, 2, 3, 4, 5, 6, 8, 10], Ints(versions[1].GetProperty("episodes")));
        Assert.Equal(0, versions[1].GetProperty("duplicate_count").GetInt32());
        Assert.Equal(8, versions[1].GetProperty("collection_ids").GetArrayLength());
    }

    [Fact]
    public async Task Versions_AndThePlanCountAPathOnDiskOnlyWhenTheFileExists()
    {
        var (series, collections) = await Edgerunners();
        var present = collections[("4K", 1)];
        var renamed = collections[("4K", 2)];
        var file = Path.Combine(_dir, "e01 [4K].mkv");
        await System.IO.File.WriteAllTextAsync(file, "x");
        await using (var db = await _db.CreateDbContextAsync())
        {
            (await db.Collections.FindAsync(present.Id))!.LocalPath = file;
            (await db.Collections.FindAsync(renamed.Id))!.LocalPath = Path.Combine(_dir, "e02 [4K 4k].mkv");
            await db.SaveChangesAsync();
        }

        var season = await Season(series.Id, 2);
        var rows = season.GetProperty("versions").EnumerateArray().SelectMany(v => v.GetProperty("collections").EnumerateArray())
            .ToDictionary(c => c.GetProperty("id").GetInt32());
        Assert.True(rows[present.Id].GetProperty("on_disk").GetBoolean());
        Assert.False(rows[present.Id].GetProperty("local_missing").GetBoolean());
        Assert.False(rows[renamed.Id].GetProperty("on_disk").GetBoolean());
        Assert.True(rows[renamed.Id].GetProperty("local_missing").GetBoolean());

        var plan = await Json(await _http.GetAsync(
            $"/series/{series.Id}/download-plan?season=2&version={Uri.EscapeDataString(UhdKey)}&fill_gaps=false"));
        var planned = Assert.Single(plan.GetProperty("seasons").EnumerateArray());
        Assert.Equal([present.Id], Ints(planned.GetProperty("already_on_disk")));
        Assert.Contains(renamed.Id, planned.GetProperty("collections").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()));
        Assert.Equal(1, plan.GetProperty("already_on_disk_count").GetInt32());
    }

    [Fact]
    public async Task Versions_AnswersNotFoundForAnUnknownSeries() =>
        Assert.Equal("Series not found", await Detail(await _http.GetAsync("/series/999/versions"), HttpStatusCode.NotFound));

    [Fact]
    public async Task Rename_WritesNotesOnEveryCollectionAndAnEmptyLabelClearsThem()
    {
        var (series, collections) = await Edgerunners();
        var url = $"/series/{series.Id}/seasons/2/versions/rename";

        var season = await Json(await _http.PostAsync(url, Body(new { key = UhdKey, label = " Dolby Vision " })));

        var renamed = season.GetProperty("versions").EnumerateArray().Single(v => v.GetProperty("manual").GetBoolean());
        Assert.Equal("notes:Dolby Vision", renamed.GetProperty("key").GetString());
        Assert.Equal("Dolby Vision", renamed.GetProperty("label").GetString());
        await using (var db = await _db.CreateDbContextAsync())
        {
            var fourK = collections.Where(c => c.Key.Quality == "4K").Select(c => c.Value.Id).ToList();
            Assert.All(await db.Collections.Where(c => fourK.Contains(c.Id)).ToListAsync(), c => Assert.Equal("Dolby Vision", c.Notes));
            Assert.Null((await db.Collections.FindAsync(collections[("1080p", 1)].Id))!.Notes);
        }

        season = await Json(await _http.PostAsync(url, Body(new { key = "notes:Dolby Vision", label = "" })));
        Assert.Contains(season.GetProperty("versions").EnumerateArray(), v => v.GetProperty("key").GetString() == UhdKey);
    }

    [Fact]
    public async Task Rename_AnswersNotFoundOrUnprocessable()
    {
        var (series, _) = await Edgerunners();

        Assert.Equal("Version not found in season 2", await Detail(
            await _http.PostAsync($"/series/{series.Id}/seasons/2/versions/rename", Body(new { key = "nope", label = "x" })),
            HttpStatusCode.NotFound));
        Assert.Equal("Season not found", await Detail(
            await _http.PostAsync($"/series/{series.Id}/seasons/9/versions/rename", Body(new { key = HdKey, label = "x" })),
            HttpStatusCode.NotFound));
        Assert.Equal("key is required", await Detail(
            await _http.PostAsync($"/series/{series.Id}/seasons/2/versions/rename", Body(new { label = "x" })),
            (HttpStatusCode)422));
    }

    [Fact]
    public async Task Plan_FillsOrSkipsTheGapsOfTheChosenVersion()
    {
        var (series, collections) = await Edgerunners();
        var key = Uri.EscapeDataString(UhdKey);

        var filled = await Json(await _http.GetAsync($"/series/{series.Id}/download-plan?season=2&version={key}"));
        var skipped = await Json(await _http.GetAsync($"/series/{series.Id}/download-plan?season=2&version={key}&fill_gaps=false"));

        Assert.True(filled.GetProperty("fill_gaps").GetBoolean());
        Assert.Equal(10, filled.GetProperty("collection_count").GetInt32());
        Assert.Equal(8 * 300 + 2 * 100, filled.GetProperty("size_bytes").GetInt64());
        var season = Assert.Single(filled.GetProperty("seasons").EnumerateArray());
        Assert.Equal([7, 9], season.GetProperty("filled_gaps").EnumerateArray().Select(g => g.GetProperty("episode").GetInt32()));
        Assert.Equal(HdKey, season.GetProperty("filled_gaps")[0].GetProperty("version_key").GetString());
        Assert.Contains(collections[("1080p", 7)].Id, season.GetProperty("collections").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()));

        Assert.Equal(8, skipped.GetProperty("collection_count").GetInt32());
        Assert.Equal([7, 9], Ints(skipped.GetProperty("seasons")[0].GetProperty("skipped_gaps")));
        Assert.Empty(await QueuedCollections());
    }

    [Fact]
    public async Task Plan_CoversTheWholeSeriesWithTheDefaultOrAChosenVersionPerSeason()
    {
        var (series, collections) = await Edgerunners();

        var defaults = await Json(await _http.GetAsync($"/series/{series.Id}/download-plan"));
        var chosen = await Json(await _http.GetAsync(
            $"/series/{series.Id}/download-plan?fill_gaps=false&version_2={Uri.EscapeDataString(UhdKey)}"));

        var seasons = defaults.GetProperty("seasons").EnumerateArray().ToList();
        Assert.Equal([1, 2], seasons.Select(s => s.GetProperty("season").GetInt32()));
        Assert.Equal(HdKey, seasons[1].GetProperty("version_key").GetString());
        Assert.Equal(11, defaults.GetProperty("collection_count").GetInt32());
        Assert.Equal(9, chosen.GetProperty("collection_count").GetInt32());
        Assert.Equal([collections[("720p", 1)].Id], chosen.GetProperty("seasons")[0].GetProperty("collections")
            .EnumerateArray().Select(c => c.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Plan_RejectsUnknownChoicesAndBadParameters()
    {
        var (series, _) = await Edgerunners();

        Assert.Equal("Version not found in season 2", await Detail(
            await _http.GetAsync($"/series/{series.Id}/download-plan?season=2&version=nope"), HttpStatusCode.NotFound));
        Assert.Equal("Season not found", await Detail(
            await _http.GetAsync($"/series/{series.Id}/download-plan?season=7"), HttpStatusCode.NotFound));
        Assert.Equal("Series not found", await Detail(
            await _http.GetAsync("/series/999/download-plan"), HttpStatusCode.NotFound));
        Assert.Equal("fill_gaps must be true or false", await Detail(
            await _http.GetAsync($"/series/{series.Id}/download-plan?fill_gaps=maybe"), (HttpStatusCode)422));
        Assert.Equal("version needs season; use version_N for a whole-series plan", await Detail(
            await _http.GetAsync($"/series/{series.Id}/download-plan?version=x"), (HttpStatusCode)422));
    }

    [Fact]
    public async Task EnqueueSeason_WithAVersionQueuesItAndReportsWhatItSkipped()
    {
        var (series, collections) = await Edgerunners();
        var onDisk = collections[("4K", 1)];
        var file = Path.Combine(_dir, "e01.mkv");
        await System.IO.File.WriteAllTextAsync(file, "x");
        await using (var db = await _db.CreateDbContextAsync())
        {
            (await db.Collections.FindAsync(onDisk.Id))!.LocalPath = file;
            await db.SaveChangesAsync();
        }
        var queuedBefore = collections[("4K", 2)].Id;
        await _http.PostAsync($"/downloads/enqueue/collection/{queuedBefore}", null);

        var body = await Json(await _http.PostAsync($"/downloads/enqueue/series/{series.Id}/season/2",
            Body(new { version = UhdKey, fill_gaps = false })));

        Assert.Equal("ok", body.GetProperty("status").GetString());
        Assert.Equal("Enqueued 6 collections for season 2", body.GetProperty("message").GetString());
        Assert.Equal(6, body.GetProperty("enqueued").GetInt32());
        var season = body.GetProperty("plan").GetProperty("seasons")[0];
        Assert.Equal([onDisk.Id], Ints(season.GetProperty("already_on_disk")));
        Assert.Equal([queuedBefore], Ints(season.GetProperty("already_queued")));
        Assert.Equal([7, 9], Ints(season.GetProperty("skipped_gaps")));
        var expected = collections.Where(c => c.Key.Quality == "4K").Select(c => c.Value.Id).Where(id => id != onDisk.Id).Order();
        Assert.Equal(expected, await QueuedCollections());
    }

    [Fact]
    public async Task EnqueueSeason_WithAnEmptyBodyObjectUsesTheDefaultVersionAndFillsGaps()
    {
        var (series, collections) = await Edgerunners();

        var body = await Json(await _http.PostAsync($"/downloads/enqueue/series/{series.Id}/season/2", Body(new { })));

        Assert.Equal(10, body.GetProperty("enqueued").GetInt32());
        Assert.Equal(collections.Where(c => c.Key.Quality == "1080p").Select(c => c.Value.Id).Order(), await QueuedCollections());
    }

    [Fact]
    public async Task EnqueueSeries_WithVersionsQueuesOnePerSeason()
    {
        var (series, collections) = await Edgerunners();

        var body = await Json(await _http.PostAsync($"/downloads/enqueue/series/{series.Id}",
            Body(new { versions = new Dictionary<string, string> { ["2"] = UhdKey }, fill_gaps = true })));

        Assert.Equal("Enqueued 11 collections for series", body.GetProperty("message").GetString());
        var expected = collections
            .Where(c => c.Key.Quality is "4K" or "720p" || c.Key is ("1080p", 7) or ("1080p", 9))
            .Select(c => c.Value.Id).Order();
        Assert.Equal(expected, await QueuedCollections());
    }

    [Fact]
    public async Task EnqueueWithVersions_RejectsUnknownChoices()
    {
        var (series, _) = await Edgerunners();

        Assert.Equal("Version not found in season 2", await Detail(
            await _http.PostAsync($"/downloads/enqueue/series/{series.Id}/season/2", Body(new { version = "nope" })),
            HttpStatusCode.NotFound));
        Assert.Equal("versions must be keyed by season number", await Detail(
            await _http.PostAsync($"/downloads/enqueue/series/{series.Id}",
                Body(new { versions = new Dictionary<string, string> { ["two"] = HdKey } })),
            (HttpStatusCode)422));
        Assert.Empty(await QueuedCollections());
    }

    [Fact]
    public async Task EnqueueWithoutBody_QueuesEveryCollectionAsBefore()
    {
        var (series, collections) = await Edgerunners();
        await using (var db = await _db.CreateDbContextAsync())
        {
            (await db.Collections.FindAsync(collections[("4K", 1)].Id))!.LocalPath = "/data/media/e01.mkv";
            await db.SaveChangesAsync();
        }

        var season = await Json(await _http.PostAsync($"/downloads/enqueue/series/{series.Id}/season/2", null));
        Assert.Equal("ok", season.GetProperty("status").GetString());
        Assert.Equal("Enqueued 18 collections for season 2", season.GetProperty("message").GetString());
        Assert.False(season.TryGetProperty("plan", out _));

        var whole = await Json(await _http.PostAsync($"/downloads/enqueue/series/{series.Id}", null));
        Assert.Equal("Enqueued 1 collections for series", whole.GetProperty("message").GetString());
        Assert.Equal(collections.Values.Select(c => c.Id).Order(), await QueuedCollections());
    }
}
