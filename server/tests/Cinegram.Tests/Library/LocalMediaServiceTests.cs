using Cinegram.Data.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;
using Cinegram.Data;
using Cinegram.Jellyfin;
using Cinegram.Library;
using Cinegram.MediaFiles;
using Cinegram.Tests.Data;
using Cinegram.Tmdb;

namespace Cinegram.Tests.Library;

public class LocalMediaServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-local-media-test-").FullName;
    private readonly IDbContextFactory<CinegramDb> _db;
    private readonly LocalMediaService _localMedia;

    public LocalMediaServiceTests()
    {
        var path = Path.Combine(_dir, "database.db");
        CinegramDbTests.CreateBackendDatabase(path, Baseline.LegacyAlembicRevision);
        _db = new PooledDbContextFactory<CinegramDb>(
            new DbContextOptionsBuilder<CinegramDb>().UseSqlite(CinegramDb.ConnectionString(path)).Options);
        Directory.CreateDirectory(Path.Combine(_dir, "movies"));
        Directory.CreateDirectory(Path.Combine(_dir, "shows"));
        var library = new LibraryPaths(Path.Combine(_dir, "movies"), Path.Combine(_dir, "shows"), Path.Combine(_dir, "downloads"));
        var catalog = new Catalog(_db, new CatalogIdentifier(_db, new NoTmdb()));
        var jellyfin = new JellyfinSettings(null, null, [new PathMapping("/jellyfin/movies", library.MoviesDir)]);
        _localMedia = new LocalMediaService(catalog, library, _db, jellyfin);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task A_library_original_an_upload_read_from_is_not_deleted()
    {
        var file = WriteMovie("Cariño, Cuánto Te Odio (2021).mkv");
        var collectionId = await AddCollectionAsync(file);
        await AddUploadAsync("/jellyfin/movies/Cariño, Cuánto Te Odio (2021).mkv");

        var (ok, error) = await _localMedia.DeleteLocalCopyAsync(collectionId);

        Assert.False(ok);
        Assert.Contains("uploaded", error);
        Assert.True(File.Exists(file));
        Assert.Equal(file, await LocalPathAsync(collectionId));
    }

    [Fact]
    public async Task A_downloaded_file_is_deleted_even_when_another_file_of_the_title_was_uploaded()
    {
        var file = WriteMovie("Cariño, Cuánto Te Odio (2021) (6).mkv");
        var collectionId = await AddCollectionAsync(file);
        await AddUploadAsync("/jellyfin/movies/Cariño, Cuánto Te Odio (2021).mkv");

        var (ok, _) = await _localMedia.DeleteLocalCopyAsync(collectionId);

        Assert.True(ok);
        Assert.False(File.Exists(file));
        Assert.Null(await LocalPathAsync(collectionId));
    }

    [Fact]
    public async Task A_local_path_that_is_not_a_video_is_not_deleted()
    {
        var file = WriteMovie("folder.jpg");
        var collectionId = await AddCollectionAsync(file);

        var (ok, error) = await _localMedia.DeleteLocalCopyAsync(collectionId);

        Assert.False(ok);
        Assert.Contains("not a video", error);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task A_local_path_outside_the_library_is_not_deleted()
    {
        var file = Path.Combine(_dir, "database.db");
        var collectionId = await AddCollectionAsync(Path.Combine(_dir, "movies", "..", "database.db"));

        var (ok, _) = await _localMedia.DeleteLocalCopyAsync(collectionId);

        Assert.False(ok);
        Assert.True(File.Exists(file));
    }

    private string WriteMovie(string name)
    {
        var path = Path.Combine(_dir, "movies", name);
        File.WriteAllText(path, "video");
        return path;
    }

    private async Task<int> AddCollectionAsync(string localPath)
    {
        await using var db = await _db.CreateDbContextAsync();
        var collection = new Collection { Name = Path.GetFileNameWithoutExtension(localPath), LocalPath = localPath };
        db.Collections.Add(collection);
        await db.SaveChangesAsync();
        return collection.Id;
    }

    private async Task AddUploadAsync(string reportedPath)
    {
        await using var db = await _db.CreateDbContextAsync();
        db.UploadTasks.Add(new UploadTask
        {
            JellyfinId = Guid.NewGuid().ToString(), MediaType = "movie", Path = reportedPath, Title = "Movie", Status = "completed",
        });
        await db.SaveChangesAsync();
    }

    private async Task<string?> LocalPathAsync(int collectionId)
    {
        await using var db = await _db.CreateDbContextAsync();
        return await db.Collections.Where(c => c.Id == collectionId).Select(c => c.LocalPath).SingleAsync();
    }

    private sealed class NoTmdb : ITmdbLookup
    {
        public Task<TmdbTitle?> IdentifyByFilenameAsync(string filename, CancellationToken ct = default) => Task.FromResult<TmdbTitle?>(null);
        public Task<TmdbTitle?> IdentifyByTmdbIdAsync(int tmdbId, string? mediaTypeHint, CancellationToken ct = default) => Task.FromResult<TmdbTitle?>(null);
        public Task<int?> GetTvdbIdAsync(int tvId, CancellationToken ct = default) => Task.FromResult<int?>(null);
        public Task<TmdbTitle?> GetAsync(string mediaType, int tmdbId, CancellationToken ct = default) => Task.FromResult<TmdbTitle?>(null);
        public Task<IReadOnlyList<TmdbSearchHit>> SearchAsync(string query, string kind, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TmdbSearchHit>>([]);
        public Task<TmdbPosters> GetPostersAsync(string mediaType, int tmdbId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
