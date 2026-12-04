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
using Cinegram.Tests.Jellyfin;
using Cinegram.Titles;
using Cinegram.Tmdb;

namespace Cinegram.Tests.Titles;

public class TitleEndpointsTests : IAsyncLifetime
{
    private const string JellyfinMovieId = "jfmovie1";
    private const string JellyfinSeriesId = "jfseries1";

    private const string JellyfinMovie = """
        {"Items":[{"Id":"jfmovie1","Name":"Cariño, cuánto te odio","OriginalTitle":"The Hating Game","Type":"Movie",
          "PremiereDate":"2021-12-09T00:00:00.0000000Z","ProductionYear":2021,"OfficialRating":"R",
          "CommunityRating":7.273,"RunTimeTicks":61513960000,"Overview":"Lucy y Joshua.","Taglines":[],
          "Genres":["Drama","Comedia"],
          "People":[{"Name":"Lucy Hale","Id":"p1","Role":"Lucy Hutton","Type":"Actor","PrimaryImageTag":"t1"},
                    {"Name":"Austin Stowell","Id":"p2","Role":"Joshua","Type":"Actor"},
                    {"Name":"Peter Hutchings","Id":"p3","Type":"Director"}],
          "Studios":[{"Name":"BCDF Pictures","Id":"s1"}],
          "ImageTags":{"Primary":"poster1"},"BackdropImageTags":["back1"],
          "ProviderIds":{"Tmdb":"603661"}}]}
        """;

    private const string JellyfinSeries = """
        {"Items":[{"Id":"jfseries1","Name":"Cyberpunk: Edgerunners","OriginalTitle":"Cyberpunk: Edgerunners","Type":"Series",
          "PremiereDate":"2022-09-13T00:00:00.0000000Z","ProductionYear":2022,"OfficialRating":"TV-MA",
          "CommunityRating":8.5,"RunTimeTicks":16200000000,"Overview":"Night City.","Taglines":["Tagline"],
          "Genres":["Anime"],"People":[{"Name":"KENN","Id":"p9","Role":"David","Type":"Actor"}],
          "Studios":[{"Name":"Netflix","Id":"n1"}],"ImageTags":{},"BackdropImageTags":[],
          "ProviderIds":{"Tmdb":"105248"}}]}
        """;

    private const string JellyfinSeriesChildren = """
        {"Items":[{"Type":"Season","IndexNumber":0},{"Type":"Season","IndexNumber":1},{"Type":"Season","IndexNumber":2},
          {"Type":"Episode","IndexNumber":1,"ParentIndexNumber":0},
          {"Type":"Episode","IndexNumber":1,"ParentIndexNumber":1},{"Type":"Episode","IndexNumber":2,"ParentIndexNumber":1},
          {"Type":"Episode","IndexNumber":1,"ParentIndexNumber":2,"LocationType":"Virtual"}]}
        """;

    private const string TmdbMovie = """
        {"id":131631,"title":"Los Juegos del Hambre: Sinsajo - Parte 1","original_title":"The Hunger Games: Mockingjay - Part 1",
         "release_date":"2014-11-19","runtime":123,"genres":[{"id":878,"name":"Ciencia ficción"},{"id":12,"name":"Aventura"}],
         "vote_average":6.83,"vote_count":17370,"tagline":"El fuego arde.","overview":"Katniss.",
         "backdrop_path":"/back.jpg","poster_path":"/poster.jpg",
         "production_companies":[{"name":"Lionsgate"},{"name":"Color Force"}],
         "credits":{"cast":[{"name":"A1","character":"C1","profile_path":"/a1.jpg"},{"name":"A2","character":"C2"},
                            {"name":"A3"},{"name":"A4"},{"name":"A5"},{"name":"A6"},{"name":"A7"},{"name":"A8"},{"name":"A9"}],
                    "crew":[{"name":"Francis Lawrence","job":"Director"},{"name":"Someone","job":"Writer"}]},
         "release_dates":{"results":[
           {"iso_3166_1":"US","release_dates":[{"certification":"PG-13"}]},
           {"iso_3166_1":"ES","release_dates":[{"certification":""},{"certification":"12"}]}]}}
        """;

    private const string TmdbSeries = """
        {"id":200,"name":"Serie","original_name":"Serie","first_air_date":"2020-01-02","episode_run_time":[],
         "last_episode_to_air":{"runtime":31},"number_of_seasons":2,"number_of_episodes":20,"tagline":"",
         "vote_average":8.497,"vote_count":0,"overview":"",
         "genres":[{"name":"Animación"}],"created_by":[{"name":"Creator One"}],"networks":[{"name":"Netflix"}],
         "credits":{"cast":[]},
         "content_ratings":{"results":[{"iso_3166_1":"US","rating":"TV-MA"},{"iso_3166_1":"ES","rating":"16"}]}}
        """;

    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-titles-test-").FullName;
    private readonly List<WebApplication> _apps = [];
    private DateTimeOffset _now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private Func<HttpRequestMessage, Task<HttpResponseMessage>> _tmdbAnswer = null!;

    private const string ShowsMapping = "/media/disco/Series";
    private const string ShowsDir = "/data/media/Series";

    private string _jellyfinFiles = """{"Items":[]}""";
    private readonly HashSet<string> _onDisk = new(StringComparer.Ordinal);

    private RecordingHandler Jellyfin { get; }

    private Task<HttpResponseMessage> AnswerJellyfin(HttpRequestMessage request)
    {
        var url = request.RequestUri!.PathAndQuery;
        if (url.Contains("fields=MediaSources")) return Task.FromResult(RecordingHandler.Json(_jellyfinFiles));
        if (url.Contains("includeItemTypes=Movie"))
            return Task.FromResult(RecordingHandler.Json("""{"Items":[{"Id":"jfmovie1","Name":"Cariño","ProviderIds":{"Tmdb":"603661"}}]}"""));
        if (url.Contains($"ids={JellyfinMovieId}")) return Task.FromResult(RecordingHandler.Json(JellyfinMovie));
        if (url.Contains($"ids={JellyfinSeriesId}")) return Task.FromResult(RecordingHandler.Json(JellyfinSeries));
        if (url.Contains($"parentId={JellyfinSeriesId}")) return Task.FromResult(RecordingHandler.Json(JellyfinSeriesChildren));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private RecordingHandler Tmdb { get; }

    public TitleEndpointsTests()
    {
        Jellyfin = new RecordingHandler(AnswerJellyfin);
        _tmdbAnswer = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/movie/131631")) return Task.FromResult(RecordingHandler.Json(TmdbMovie));
            if (path.EndsWith("/tv/200")) return Task.FromResult(RecordingHandler.Json(TmdbSeries));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        };
        Tmdb = new RecordingHandler(request => _tmdbAnswer(request));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var app in _apps) await app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private async Task<(HttpClient Http, IDbContextFactory<CinegramDb> Db)> Start(bool withJellyfin = true)
    {
        var path = Path.Combine(_dir, $"database-{_apps.Count}.db");
        CinegramDbTests.CreateBackendDatabase(path, Baseline.LegacyAlembicRevision);

        var series = new StubJellyfinClient(() =>
            [new JellyfinItem(JellyfinSeriesId, "Cyberpunk: Edgerunners", "/media/Cyberpunk",
                new Dictionary<string, string> { ["Tmdb"] = "105248" })]);
        var jellyfin = withJellyfin ? new JellyfinTitleClient("http://jellyfin:8096", "secret", Jellyfin) : null;

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddDbContextFactory<CinegramDb>(o => o.UseSqlite(CinegramDb.ConnectionString(path)));
        builder.Services.AddSingleton(sp => new Catalog(sp.GetRequiredService<IDbContextFactory<CinegramDb>>(), null!));
        var seriesDirectory = new JellyfinSeriesDirectory(withJellyfin ? series : null, () => _now);
        var movieDirectory = new JellyfinMovieDirectory(jellyfin, () => _now);
        builder.Services.AddSingleton(sp => new TitleFileLinks(
            sp.GetRequiredService<IDbContextFactory<CinegramDb>>(), jellyfin, seriesDirectory, movieDirectory,
            [new PathMapping(ShowsMapping, ShowsDir)], _onDisk.Contains));
        builder.Services.AddSingleton(sp => new TitleInfoReader(
            jellyfin,
            seriesDirectory,
            movieDirectory,
            new TmdbTitleClient(new TmdbSettings("key", "es-ES"), Tmdb),
            sp.GetRequiredService<IDbContextFactory<CinegramDb>>(),
            () => _now));
        var app = builder.Build();
        _apps.Add(app);
        TitleEndpoints.Map(app);
        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (new HttpClient { BaseAddress = new Uri(address) }, app.Services.GetRequiredService<IDbContextFactory<CinegramDb>>());
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<int> AddMovie(IDbContextFactory<CinegramDb> factory, int tmdbId, string? overview = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        var movie = new Movie { TmdbId = tmdbId, Title = "Movie", Overview = overview };
        db.Movies.Add(movie);
        await db.SaveChangesAsync();
        return movie.Id;
    }

    [Fact]
    public async Task A_movie_in_Jellyfin_comes_from_Jellyfin_with_proxied_images_and_its_catalogue_id()
    {
        var (http, db) = await Start();
        var movieId = await AddMovie(db, 603661);

        var info = await Json(await http.GetAsync("/titles/movie/603661"));

        Assert.Equal("jellyfin", info.GetProperty("source").GetString());
        Assert.Equal(JellyfinMovieId, info.GetProperty("jellyfin_id").GetString());
        Assert.Equal(movieId, info.GetProperty("movie_id").GetInt32());
        Assert.Equal("Cariño, cuánto te odio", info.GetProperty("title").GetString());
        Assert.Equal("The Hating Game", info.GetProperty("original_title").GetString());
        Assert.Equal(2021, info.GetProperty("year").GetInt32());
        Assert.Equal("2021-12-09", info.GetProperty("release_date").GetString());
        Assert.Equal(103, info.GetProperty("runtime_minutes").GetInt32());
        Assert.Equal("R", info.GetProperty("certification").GetString());
        Assert.Equal(7.3, info.GetProperty("rating").GetDouble());
        Assert.Equal(JsonValueKind.Null, info.GetProperty("tagline").ValueKind);
        Assert.Equal(["Drama", "Comedia"], info.GetProperty("genres").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(["Peter Hutchings"], info.GetProperty("directors").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(["BCDF Pictures"], info.GetProperty("studios").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(JsonValueKind.Null, info.GetProperty("networks").ValueKind);
        Assert.Equal("/api/jellyfin/Items/jfmovie1/Images/Backdrop?tag=back1", info.GetProperty("backdrop_url").GetString());
        Assert.Equal("/api/jellyfin/Items/jfmovie1/Images/Primary?tag=poster1", info.GetProperty("poster_url").GetString());
        var cast = info.GetProperty("cast").EnumerateArray().ToList();
        Assert.Equal(2, cast.Count);
        Assert.Equal("Lucy Hutton", cast[0].GetProperty("character").GetString());
        Assert.Equal("/api/jellyfin/Items/p1/Images/Primary?tag=t1", cast[0].GetProperty("image_url").GetString());
        Assert.Equal(JsonValueKind.Null, cast[1].GetProperty("image_url").ValueKind);
        Assert.Empty(Tmdb.Requests);
    }

    [Fact]
    public async Task A_series_in_Jellyfin_counts_its_seasons_and_episodes_without_specials()
    {
        var (http, _) = await Start();

        var info = await Json(await http.GetAsync("/titles/tv/105248"));

        Assert.Equal("jellyfin", info.GetProperty("source").GetString());
        Assert.Equal(2, info.GetProperty("seasons").GetInt32());
        Assert.Equal(3, info.GetProperty("episodes").GetInt32());
        Assert.Equal(27, info.GetProperty("runtime_minutes").GetInt32());
        Assert.Equal("2022-09-13", info.GetProperty("first_air_date").GetString());
        Assert.Equal(JsonValueKind.Null, info.GetProperty("original_title").ValueKind);
        Assert.Equal("Tagline", info.GetProperty("tagline").GetString());
        Assert.Equal(["Netflix"], info.GetProperty("networks").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(JsonValueKind.Null, info.GetProperty("backdrop_url").ValueKind);
        Assert.Equal(JsonValueKind.Null, info.GetProperty("series_id").ValueKind);
        Assert.Empty(Tmdb.Requests);
    }

    [Fact]
    public async Task A_movie_only_on_TMDB_comes_from_TMDB_with_the_Spanish_certification()
    {
        var (http, _) = await Start();

        var info = await Json(await http.GetAsync("/titles/movie/131631"));

        Assert.Equal("tmdb", info.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, info.GetProperty("jellyfin_id").ValueKind);
        Assert.Equal("The Hunger Games: Mockingjay - Part 1", info.GetProperty("original_title").GetString());
        Assert.Equal(2014, info.GetProperty("year").GetInt32());
        Assert.Equal(123, info.GetProperty("runtime_minutes").GetInt32());
        Assert.Equal("12", info.GetProperty("certification").GetString());
        Assert.Equal(6.8, info.GetProperty("rating").GetDouble());
        Assert.Equal(17370, info.GetProperty("vote_count").GetInt32());
        Assert.Equal("El fuego arde.", info.GetProperty("tagline").GetString());
        Assert.Equal(["Francis Lawrence"], info.GetProperty("directors").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(["Lionsgate", "Color Force"], info.GetProperty("studios").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal("https://image.tmdb.org/t/p/w1280/back.jpg", info.GetProperty("backdrop_url").GetString());
        Assert.Equal("https://image.tmdb.org/t/p/w500/poster.jpg", info.GetProperty("poster_url").GetString());
        var cast = info.GetProperty("cast").EnumerateArray().ToList();
        Assert.Equal(8, cast.Count);
        Assert.Equal("https://image.tmdb.org/t/p/w185/a1.jpg", cast[0].GetProperty("image_url").GetString());
        var request = Assert.Single(Tmdb.Requests);
        Assert.Contains("language=es-ES", request);
        Assert.Contains("append_to_response=credits%2Crelease_dates", request.Replace(",", "%2C"));
    }

    [Fact]
    public async Task A_series_only_on_TMDB_reads_creators_networks_counts_and_the_last_episode_runtime()
    {
        var (http, _) = await Start();

        var info = await Json(await http.GetAsync("/titles/tv/200"));

        Assert.Equal("tmdb", info.GetProperty("source").GetString());
        Assert.Equal("16", info.GetProperty("certification").GetString());
        Assert.Equal(31, info.GetProperty("runtime_minutes").GetInt32());
        Assert.Equal(2, info.GetProperty("seasons").GetInt32());
        Assert.Equal(20, info.GetProperty("episodes").GetInt32());
        Assert.Equal(["Creator One"], info.GetProperty("creators").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(["Netflix"], info.GetProperty("networks").EnumerateArray().Select(g => g.GetString()));
        Assert.Equal(JsonValueKind.Null, info.GetProperty("directors").ValueKind);
        Assert.Equal(JsonValueKind.Null, info.GetProperty("rating").ValueKind);
        Assert.Equal(JsonValueKind.Null, info.GetProperty("tagline").ValueKind);
        Assert.Equal(JsonValueKind.Null, info.GetProperty("overview").ValueKind);
        Assert.Contains("content_ratings", Assert.Single(Tmdb.Requests));
    }

    [Fact]
    public async Task Without_Jellyfin_every_title_comes_from_TMDB()
    {
        var (http, _) = await Start(withJellyfin: false);
        _tmdbAnswer = _ => Task.FromResult(RecordingHandler.Json(TmdbMovie.Replace("131631", "603661")));

        var info = await Json(await http.GetAsync("/titles/movie/603661"));

        Assert.Equal("tmdb", info.GetProperty("source").GetString());
        Assert.Empty(Jellyfin.Requests);
    }

    [Fact]
    public async Task A_Jellyfin_failure_on_the_details_falls_back_to_TMDB()
    {
        var (_, db) = await Start();
        var failing = new RecordingHandler(request => request.RequestUri!.PathAndQuery.Contains("includeItemTypes=Movie")
            ? Task.FromResult(RecordingHandler.Json("""{"Items":[{"Id":"jfmovie1","ProviderIds":{"Tmdb":"131631"}}]}"""))
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var reader = new TitleInfoReader(
            new JellyfinTitleClient("http://jellyfin:8096", "secret", failing),
            new JellyfinSeriesDirectory(null),
            new JellyfinMovieDirectory(new JellyfinTitleClient("http://jellyfin:8096", "secret", failing)),
            new TmdbTitleClient(new TmdbSettings("key", "es-ES"), Tmdb),
            db);

        var info = await reader.GetAsync("movie", 131631);

        Assert.Equal("tmdb", info!.Source);
        Assert.Equal(1, failing.Count("ids=jfmovie1"));
    }

    [Fact]
    public async Task An_id_neither_source_knows_is_404()
    {
        var (http, _) = await Start();

        var response = await http.GetAsync("/titles/movie/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_media_type_is_404()
    {
        var (http, _) = await Start();

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/titles/book/1")).StatusCode);
        Assert.Empty(Tmdb.Requests);
    }

    [Fact]
    public async Task TMDB_down_for_a_title_not_in_Jellyfin_is_502_and_is_retried_next_time()
    {
        var (http, _) = await Start();
        _tmdbAnswer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var response = await http.GetAsync("/titles/movie/131631");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("TMDB", body.GetProperty("detail").GetString());
        Assert.DoesNotContain("key", body.GetProperty("detail").GetString());

        _tmdbAnswer = _ => Task.FromResult(RecordingHandler.Json(TmdbMovie));
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/titles/movie/131631")).StatusCode);
        Assert.Equal(2, Tmdb.Requests.Count);
    }

    [Fact]
    public async Task TMDB_down_does_not_matter_for_a_title_in_Jellyfin()
    {
        var (http, _) = await Start();
        _tmdbAnswer = _ => throw new HttpRequestException("down");

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/titles/movie/603661")).StatusCode);
    }

    [Fact]
    public async Task Repeated_requests_are_served_from_the_cache_until_it_expires()
    {
        var (http, _) = await Start();

        await Json(await http.GetAsync("/titles/movie/131631"));
        await Json(await http.GetAsync("/titles/movie/131631"));
        await Json(await http.GetAsync("/titles/movie/603661"));
        await Json(await http.GetAsync("/titles/movie/603661"));

        Assert.Single(Tmdb.Requests);
        Assert.Equal(1, Jellyfin.Count("ids=jfmovie1"));
        Assert.Equal(1, Jellyfin.Count("includeItemTypes=Movie"));

        _now += TitleInfoReader.JellyfinCacheFor + TimeSpan.FromSeconds(1);
        await Json(await http.GetAsync("/titles/movie/603661"));
        Assert.Equal(2, Jellyfin.Count("ids=jfmovie1"));
        await Json(await http.GetAsync("/titles/movie/131631"));
        Assert.Single(Tmdb.Requests);

        _now += TitleInfoReader.TmdbCacheFor;
        await Json(await http.GetAsync("/titles/movie/131631"));
        Assert.Equal(2, Tmdb.Requests.Count);
    }

    [Fact]
    public async Task Concurrent_requests_for_the_same_title_share_one_TMDB_request()
    {
        var (http, _) = await Start();
        var release = new TaskCompletionSource();
        _tmdbAnswer = async _ =>
        {
            await release.Task;
            return RecordingHandler.Json(TmdbMovie);
        };

        var requests = Enumerable.Range(0, 8).Select(_ => http.GetAsync("/titles/movie/131631")).ToList();
        await Task.Delay(200);
        release.SetResult();
        var responses = await Task.WhenAll(requests);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(Tmdb.Requests);
    }

    [Fact]
    public async Task A_catalogue_title_without_an_overview_gets_the_one_from_the_info()
    {
        var (http, db) = await Start();
        var movieId = await AddMovie(db, 131631);

        var info = await Json(await http.GetAsync("/titles/movie/131631"));

        Assert.Equal(movieId, info.GetProperty("movie_id").GetInt32());
        await using var context = await db.CreateDbContextAsync();
        Assert.Equal("Katniss.", (await context.Movies.SingleAsync()).Overview);
    }

    [Fact]
    public async Task A_catalogue_overview_that_is_already_set_is_kept()
    {
        var (http, db) = await Start();
        await AddMovie(db, 131631, "Mine.");

        await Json(await http.GetAsync("/titles/movie/131631"));

        await using var context = await db.CreateDbContextAsync();
        Assert.Equal("Mine.", (await context.Movies.SingleAsync()).Overview);
    }

    [Fact]
    public async Task A_series_overview_is_backfilled_too()
    {
        var (http, db) = await Start();
        await using (var context = await db.CreateDbContextAsync())
        {
            context.Series.Add(new Series { TmdbId = 105248 });
            await context.SaveChangesAsync();
        }

        var info = await Json(await http.GetAsync("/titles/tv/105248"));

        Assert.True(info.GetProperty("series_id").GetInt32() > 0);
        await using var check = await db.CreateDbContextAsync();
        Assert.Equal("Night City.", (await check.Series.SingleAsync()).Overview);
    }

    [Fact]
    public async Task Uploaded_check_matches_name_and_size_or_the_first_volume_under_the_same_title()
    {
        var (http, db) = await Start();
        await using (var context = await db.CreateDbContextAsync())
        {
            var movie = new Movie { TmdbId = 603661, Title = "Cariño" };
            var other = new Movie { TmdbId = 1, Title = "Other" };
            context.AddRange(
                new Collection { Movie = movie, Name = "1080p", Files = [new TelegramFile { MessageId = 1, Filename = "Hating.1080p.mkv", Filesize = 100 }] },
                new Collection { Movie = movie, Name = "4K", Files = [new TelegramFile { MessageId = 2, Filename = "Hating.2160p.zip.001", Filesize = 50 }] },
                new Collection { Movie = other, Name = "x", Files = [new TelegramFile { MessageId = 3, Filename = "Elsewhere.mkv", Filesize = 7 }] });
            await context.SaveChangesAsync();
        }

        var response = await http.PostAsJsonAsync("/titles/movie/603661/uploaded", new object[]
        {
            new { name = "Hating.1080p.mkv", size = 100 },
            new { name = "Hating.1080p.mkv", size = 101 },
            new { name = "Hating.2160p.mkv", size = 9000 },
            new { name = "Elsewhere.mkv", size = 7 },
            new { name = "Hating.1080p.mkv" },
        });

        var checks = (await Json(response)).EnumerateArray().ToList();
        Assert.Equal([true, false, true, false, true], checks.Select(c => c.GetProperty("uploaded").GetBoolean()));
        Assert.Equal("Hating.1080p.mkv", checks[0].GetProperty("name").GetString());
        Assert.Equal(100, checks[0].GetProperty("size").GetInt64());
        Assert.Equal(JsonValueKind.Null, checks[4].GetProperty("size").ValueKind);
    }

    [Fact]
    public async Task Uploaded_check_for_a_series_looks_at_season_and_episode_collections()
    {
        var (http, db) = await Start();
        await using (var context = await db.CreateDbContextAsync())
        {
            var season = new Season { SeasonNumber = 1, Series = new Series { TmdbId = 105248 } };
            var episode = new Episode { EpisodeNumber = 1, Season = season };
            context.AddRange(
                new Collection { Episode = episode, Name = "E01", Files = [new TelegramFile { MessageId = 1, Filename = "S01E01.mkv", Filesize = 10 }] },
                new Collection { Season = season, Name = "Pack", Files = [new TelegramFile { MessageId = 2, Filename = "S01E02.mkv", Filesize = 20 }] });
            await context.SaveChangesAsync();
        }

        var response = await http.PostAsJsonAsync("/titles/tv/105248/uploaded", new object[]
        {
            new { name = "S01E01.mkv", size = 10 },
            new { name = "S01E02.mkv", size = 20 },
            new { name = "S01E03.mkv", size = 30 },
        });

        var checks = (await Json(response)).EnumerateArray().Select(c => c.GetProperty("uploaded").GetBoolean());
        Assert.Equal([true, true, false], checks);
    }

    [Fact]
    public async Task Uploaded_check_flags_a_file_of_the_same_size_under_another_name_without_counting_it_as_uploaded()
    {
        var (http, db) = await Start();
        await using (var context = await db.CreateDbContextAsync())
        {
            var season = new Season { SeasonNumber = 2, Series = new Series { TmdbId = 105248 } };
            var episode = new Episode { EpisodeNumber = 1, Season = season };
            var other = new Movie { TmdbId = 1, Title = "Other" };
            context.AddRange(
                new Collection { Episode = episode, Name = "E01", Files = [new TelegramFile { MessageId = 1, Filename = "S2 - 01.mkv", Filesize = 10 }] },
                new Collection { Movie = other, Name = "x", Files = [new TelegramFile { MessageId = 2, Filename = "Elsewhere.mkv", Filesize = 30 }] });
            await context.SaveChangesAsync();
        }

        var response = await http.PostAsJsonAsync("/titles/tv/105248/uploaded", new object[]
        {
            new { name = "S02E01 - [1080p].mkv", size = 10 },
            new { name = "S2 - 01.mkv", size = 10 },
            new { name = "S02E02 - [1080p].mkv", size = 30 },
            new { name = "S02E03 - [1080p].mkv" },
        });

        var checks = (await Json(response)).EnumerateArray().ToList();
        Assert.Equal([false, true, false, false], checks.Select(c => c.GetProperty("uploaded").GetBoolean()));
        Assert.Equal([true, false, false, false], checks.Select(c => c.GetProperty("size_match").GetBoolean()));
    }

    [Fact]
    public async Task Uploaded_check_rejects_files_without_a_name()
    {
        var (http, _) = await Start();

        var response = await http.PostAsJsonAsync("/titles/movie/1/uploaded", new object[] { new { size = 1 } });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    private static async Task<(int Hd, int Uhd)> AddEdgerunnersEpisode(IDbContextFactory<CinegramDb> db, string? uhdPath)
    {
        await using var context = await db.CreateDbContextAsync();
        var season = new Season { SeasonNumber = 2, Series = new Series { TmdbId = 105248 } };
        var episode = new Episode { EpisodeNumber = 1, Season = season };
        var hd = new Collection
        {
            Episode = episode, Name = "S2 - 01", LocalPath = $"{ShowsDir}/Cyberpunk/Season 02/S02E01 - [1080p].mkv",
            Files = [new TelegramFile { MessageId = 1, Filename = "S2 - 01.mkv", Filesize = 100 }],
        };
        var uhd = new Collection
        {
            Episode = episode, Name = "S2 - 01 [4K]", LocalPath = uhdPath,
            Files = [new TelegramFile { MessageId = 2, Filename = "S2 - 01 [4K].mkv", Filesize = 300 }],
        };
        context.AddRange(hd, uhd);
        await context.SaveChangesAsync();
        return (hd.Id, uhd.Id);
    }

    [Fact]
    public async Task Uploaded_check_pairs_each_file_with_its_collection_by_path_or_by_size_in_the_same_episode()
    {
        var (http, db) = await Start();
        var (hd, uhd) = await AddEdgerunnersEpisode(db, $"{ShowsDir}/Cyberpunk/Season 02/S02E01 - [4K 4k].mkv");

        var response = await http.PostAsJsonAsync("/titles/tv/105248/uploaded", new object[]
        {
            new { name = "S02E01 - [1080p].mkv", size = 100, path = $"{ShowsMapping}/Cyberpunk/Season 02/S02E01 - [1080p].mkv", season = 2, episode = 1 },
            new { name = "S02E01 - [4K].mkv", size = 300, path = $"{ShowsMapping}/Cyberpunk/Season 02/S02E01 - [4K].mkv", season = 2, episode = 1 },
            new { name = "S02E02 - [4K].mkv", size = 300, path = $"{ShowsMapping}/Cyberpunk/Season 02/S02E02 - [4K].mkv", season = 2, episode = 2 },
            new { name = "S02E03.mkv", size = 5 },
        });

        var checks = (await Json(response)).EnumerateArray().ToList();
        Assert.Equal(["path", "size_episode", "size_title", null], checks.Select(c => c.GetProperty("match").GetString()));
        Assert.Equal([hd, uhd, (int?)null, null], checks.Select(c => c.GetProperty("collection_id").ValueKind == JsonValueKind.Null
            ? (int?)null : c.GetProperty("collection_id").GetInt32()));
        Assert.Equal([false, false, false, false], checks.Select(c => c.GetProperty("uploaded").GetBoolean()));
        Assert.Equal([true, true, true, false], checks.Select(c => c.GetProperty("size_match").GetBoolean()));
    }

    [Fact]
    public async Task Relink_lists_the_change_without_writing_it_and_post_applies_it()
    {
        var (http, db) = await Start();
        var stale = $"{ShowsDir}/Cyberpunk/Season 02/S02E01 - [4K 4k].mkv";
        var renamed = $"{ShowsDir}/Cyberpunk/Season 02/S02E01 - [4K].mkv";
        var (_, uhd) = await AddEdgerunnersEpisode(db, stale);
        _onDisk.Add($"{ShowsDir}/Cyberpunk/Season 02/S02E01 - [1080p].mkv");
        _onDisk.Add(renamed);
        _jellyfinFiles = $$"""
            {"Items":[
              {"Type":"Episode","ParentIndexNumber":2,"IndexNumber":1,"MediaSources":[
                {"Path":"{{ShowsMapping}}/Cyberpunk/Season 02/S02E01 - [1080p].mkv","Size":100},
                {"Path":"{{ShowsMapping}}/Cyberpunk/Season 02/S02E01 - [4K].mkv","Size":300}]},
              {"Type":"Episode","ParentIndexNumber":2,"IndexNumber":2,"Path":"{{ShowsMapping}}/Cyberpunk/Season 02/S02E02.mkv"}]}
            """;

        var dry = await Json(await http.GetAsync("/titles/tv/105248/relink"));

        Assert.False(dry.GetProperty("applied").GetBoolean());
        var change = Assert.Single(dry.GetProperty("changed").EnumerateArray());
        Assert.Equal(uhd, change.GetProperty("collection_id").GetInt32());
        Assert.Equal(stale, change.GetProperty("old_path").GetString());
        Assert.Equal(renamed, change.GetProperty("new_path").GetString());
        Assert.Empty(dry.GetProperty("unresolved").EnumerateArray());
        await using (var context = await db.CreateDbContextAsync())
            Assert.Equal(stale, (await context.Collections.FindAsync(uhd))!.LocalPath);

        var applied = await Json(await http.PostAsync("/titles/tv/105248/relink", null));

        Assert.True(applied.GetProperty("applied").GetBoolean());
        await using (var context = await db.CreateDbContextAsync())
            Assert.Equal(renamed, (await context.Collections.FindAsync(uhd))!.LocalPath);
        var again = await Json(await http.GetAsync("/titles/tv/105248/relink"));
        Assert.Empty(again.GetProperty("changed").EnumerateArray());
    }

    [Fact]
    public async Task Relink_is_404_for_a_title_Jellyfin_does_not_have_or_without_Jellyfin()
    {
        var (http, _) = await Start();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/titles/movie/131631/relink")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/titles/book/1/relink")).StatusCode);

        var (offline, _) = await Start(withJellyfin: false);
        Assert.Equal(HttpStatusCode.NotFound, (await offline.PostAsync("/titles/tv/105248/relink", null)).StatusCode);
    }
}
