using System.Diagnostics;
using Cinegram.MediaFiles;
using Cinegram.Transfers;
using Xunit;

namespace Cinegram.Tests.Transfers;

/// <summary>
/// Runs the step after the Telegram transfer against real files: a temp folder holding what was
/// downloaded (split archives are built with the 7z binary the image ships) and a temp library.
/// </summary>
public class DownloadFinisherTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-finisher-test-").FullName;
    private readonly string _temp;
    private readonly string _source;
    private readonly LibraryPaths _library;
    private readonly DownloadFinisher _finisher;

    public DownloadFinisherTests()
    {
        _temp = Directory.CreateDirectory(Path.Combine(_dir, "temp", "42")).FullName;
        _source = Directory.CreateDirectory(Path.Combine(_dir, "source")).FullName;
        _library = new LibraryPaths(Path.Combine(_dir, "movies"), Path.Combine(_dir, "shows"), Path.Combine(_dir, "downloads"));
        Directory.CreateDirectory(_library.MoviesDir);
        Directory.CreateDirectory(_library.ShowsDir);
        _finisher = new DownloadFinisher(_library);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static DownloadJob Job(int season, int? episode = null, string? suffix = null, bool localMetadata = false) => new()
    {
        TaskId = 42,
        CollectionId = 7,
        MediaType = "tv",
        Title = "Historias Corrientes",
        TmdbId = 31132,
        SeasonNumber = season,
        EpisodeNumber = episode,
        Quality = "1080p",
        NameSuffix = suffix,
        LocalMetadata = localMetadata,
        Files = [],
    };

    private string Video(string dir, string name, int size)
    {
        var path = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Enumerable.Range(0, size).Select(i => (byte)(i * 7 + size)).ToArray());
        return path;
    }

    /// <summary>Packs files from the source folder into a split, store-only zip in the temp folder,
    /// the way season packs reach Telegram ("Pack.zip.001", "Pack.zip.002"...).</summary>
    private void SplitZip(string archiveName, params string[] relativePaths) => Split("zip", archiveName, relativePaths);

    private void Split(string type, string archiveName, params string[] relativePaths)
    {
        var archive = Path.Combine(_temp, archiveName);
        var info = new ProcessStartInfo("7z")
        {
            WorkingDirectory = _source,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in new[] { "a", $"-t{type}", "-mx0", "-v20k", archive }.Concat(relativePaths))
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"7z failed: {error}");
    }

    private string[] LibraryFiles() =>
        Directory.GetFiles(_dir, "*", SearchOption.AllDirectories)
            .Where(f => f.StartsWith(_library.ShowsDir) || f.StartsWith(_library.MoviesDir))
            .Select(f => Path.GetRelativePath(_dir, f))
            .Order(StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public async Task A_season_archive_of_three_episodes_lands_as_three_episodes()
    {
        var originals = new[]
        {
            Video(_source, "Historias Corrientes - Temporada 2/Regular.Show.S02E01.1080p.WEB-DL.mkv", 30_000),
            Video(_source, "Historias Corrientes - Temporada 2/Regular.Show.S02E02.1080p.WEB-DL.mkv", 31_000),
            Video(_source, "Historias Corrientes - Temporada 2/Regular.Show.S02E03.1080p.WEB-DL.mkv", 32_000),
        };
        SplitZip("Historias Corrientes - Temporada 2 (1080p).zip", "Historias Corrientes - Temporada 2");
        Assert.True(File.Exists(Path.Combine(_temp, "Historias Corrientes - Temporada 2 (1080p).zip.003")));

        var finished = await _finisher.FinishAsync(Job(2, suffix: "Latino"), _temp, null, CancellationToken.None);

        var season = Path.Combine("shows", "Historias Corrientes [tmdbid-31132]", "Season 02");
        Assert.Equal(
            [
                Path.Combine(season, "Historias Corrientes S02E01 - [1080p Latino].mkv"),
                Path.Combine(season, "Historias Corrientes S02E02 - [1080p Latino].mkv"),
                Path.Combine(season, "Historias Corrientes S02E03 - [1080p Latino].mkv"),
            ],
            LibraryFiles());
        for (var i = 0; i < 3; i++)
            Assert.Equal(File.ReadAllBytes(originals[i]), File.ReadAllBytes(finished.Placed[i].Destination));
        Assert.Null(finished.LocalPath);
        Assert.DoesNotContain(LibraryFiles(), f => f.Contains("E00"));
    }

    [Fact]
    public async Task A_scene_named_episode_in_a_season_collection_lands_as_that_episode()
    {
        Video(_temp, "Doraemon_#01x02_¡¡La_Desaparición_De_La_Máquina_Del_Tiempo!!.mp4", 10_000);

        var finished = await _finisher.FinishAsync(Job(1, localMetadata: true), _temp, null, CancellationToken.None);

        var expected = Path.Combine(_library.ShowsDir, "Historias Corrientes [tmdbid-31132]", "Season 01",
            "Historias Corrientes S01E02 - [1080p].mp4");
        Assert.Equal(expected, finished.LocalPath);
        Assert.True(File.Exists(expected));
        var nfo = File.ReadAllText(Path.ChangeExtension(expected, ".nfo"));
        Assert.Contains("<episode>2</episode>", nfo);
        Assert.DoesNotContain(LibraryFiles(), f => f.Contains("E00"));
    }

    [Fact]
    public async Task An_unnumbered_video_fails_the_pack_and_leaves_the_library_empty()
    {
        Video(_source, "pack/Show S01E01.mkv", 30_000);
        Video(_source, "pack/Show S01E02.mkv", 30_000);
        Video(_source, "pack/Bonus.mkv", 30_000);
        SplitZip("Show - Temporada 1.zip", "pack");

        var error = await Assert.ThrowsAsync<Exception>(() =>
            _finisher.FinishAsync(Job(1), _temp, null, CancellationToken.None));

        Assert.Contains("no episode number in Bonus.mkv", error.Message);
        Assert.Empty(LibraryFiles());
        Assert.Empty(Directory.GetDirectories(_library.ShowsDir));
    }

    [Fact]
    public async Task A_video_of_another_season_fails_and_leaves_the_library_empty()
    {
        Video(_temp, "Doraemon_#02x74_Crónica_De_Un_Día_A_La_Deriva_En_El_Pasado.mp4", 10_000);

        var error = await Assert.ThrowsAsync<Exception>(() =>
            _finisher.FinishAsync(Job(1), _temp, null, CancellationToken.None));

        Assert.Contains("another season", error.Message);
        Assert.Contains("(season 2)", error.Message);
        Assert.Empty(LibraryFiles());
    }

    [Fact]
    public async Task A_move_that_fails_halfway_takes_the_moved_episodes_back_out()
    {
        Video(_temp, "Show S01E01.mkv", 10_000);
        Video(_temp, "Show S01E02.mkv", 10_000);
        Directory.CreateDirectory(Path.Combine(_library.ShowsDir, "Historias Corrientes [tmdbid-31132]", "Season 01",
            "Historias Corrientes S01E02 - [1080p].mkv"));

        await Assert.ThrowsAnyAsync<IOException>(() => _finisher.FinishAsync(Job(1), _temp, null, CancellationToken.None));

        Assert.Empty(LibraryFiles());
        Assert.True(File.Exists(Path.Combine(_temp, "Show S01E01.mkv")));
    }

    [Fact]
    public async Task An_episode_collection_still_keeps_its_largest_video_as_its_own_episode()
    {
        Video(_temp, "Show S01E01 sample.mkv", 1_000);
        Video(_temp, "Some release name.mkv", 20_000);

        var finished = await _finisher.FinishAsync(Job(3, episode: 5), _temp, null, CancellationToken.None);

        var placed = Assert.Single(finished.Placed);
        Assert.EndsWith(Path.Combine("Season 03", "Historias Corrientes S03E05 - [1080p].mkv"), placed.Destination);
        Assert.Equal(20_000, new FileInfo(placed.Destination).Length);
        Assert.Equal(placed.Destination, finished.LocalPath);
    }

    [Fact]
    public async Task A_movie_still_lands_in_its_own_folder()
    {
        Video(_temp, "Origen.2010.1080p.mkv", 5_000);
        var job = new DownloadJob
        {
            TaskId = 42, CollectionId = 7, MediaType = "movie", Title = "Origen", Year = 2010, TmdbId = 27205,
            Quality = "1080p", Files = [],
        };

        var finished = await _finisher.FinishAsync(job, _temp, null, CancellationToken.None);

        Assert.Equal(Path.Combine(_library.MoviesDir, "Origen (2010) [tmdbid-27205]", "Origen (2010) - [1080p].mkv"),
            finished.LocalPath);
    }

    [Fact]
    public async Task A_split_7z_season_whose_files_only_carry_a_leading_number_lands_episode_by_episode()
    {
        string[] titles =
        [
            "01 - Nueva sangre.avi", "02 - Tiempo de titanes.avi", "03 - Cruel mar.avi",
            "04 - Gigantes de los cielos.avi", "05 - Espiritus del bosque helado.avi", "06 - La muerte de una dinastia.avi",
        ];
        var originals = titles.Select((t, i) => Video(_source, Path.Combine("caminando bien", t), 12_000 + i)).ToList();
        Split("7z", "caminando bien.7z", "caminando bien");
        Assert.True(File.Exists(Path.Combine(_temp, "caminando bien.7z.004")));

        var job = Job(1);
        job.Title = "Caminando Entre Dinosaurios";
        job.TmdbId = 1000;
        var finished = await _finisher.FinishAsync(job, _temp, null, CancellationToken.None);

        Assert.Equal(Enumerable.Range(1, 6).Select(e => (int?)e), finished.Placed.Select(p => p.EpisodeNumber));
        for (var i = 0; i < 6; i++)
        {
            Assert.EndsWith($"Caminando Entre Dinosaurios S01E0{i + 1} - [1080p].avi", finished.Placed[i].Destination);
            Assert.Equal(File.ReadAllBytes(originals[i]), File.ReadAllBytes(finished.Placed[i].Destination));
        }
        Assert.Null(finished.LocalPath);
    }

    [Fact]
    public async Task A_split_7z_season_of_bare_titles_fails_naming_them_and_leaves_the_library_empty()
    {
        Video(_source, "pack/Nueva sangre.avi", 12_000);
        Video(_source, "pack/Cruel mar.avi", 12_000);
        Split("7z", "caminando bien.7z", "pack");

        var error = await Assert.ThrowsAsync<Exception>(() =>
            _finisher.FinishAsync(Job(1), _temp, null, CancellationToken.None));

        Assert.Contains("no episode number in Cruel mar.avi, Nueva sangre.avi", error.Message);
        Assert.Empty(LibraryFiles());
    }

    [Fact]
    public async Task A_movie_whose_quality_climbs_out_of_the_library_stays_in_its_folder()
    {
        Video(_temp, "Origen.2010.1080p.mkv", 5_000);
        var job = new DownloadJob
        {
            TaskId = 42, CollectionId = 7, MediaType = "movie", Title = "Origen", Year = 2010, TmdbId = 27205,
            Quality = "1080p/../../../x", Files = [],
        };

        var finished = await _finisher.FinishAsync(job, _temp, null, CancellationToken.None);

        Assert.Equal(Path.Combine(_library.MoviesDir, "Origen (2010) [tmdbid-27205]", "Origen (2010) - [1080p.x].mkv"),
            finished.LocalPath);
        Assert.Equal([Path.Combine("movies", "Origen (2010) [tmdbid-27205]", "Origen (2010) - [1080p.x].mkv")], LibraryFiles());
    }

    [Fact]
    public async Task An_archive_with_quotes_and_spaces_in_its_name_is_extracted()
    {
        Video(_source, "It's \"Origen\" 2010.mkv", 30_000);
        Split("7z", "It's \"Origen\" -y.7z", "It's \"Origen\" 2010.mkv");
        var job = new DownloadJob
        {
            TaskId = 42, CollectionId = 7, MediaType = "movie", Title = "Origen", Year = 2010, TmdbId = 27205,
            Quality = "1080p", Files = [],
        };

        var finished = await _finisher.FinishAsync(job, _temp, null, CancellationToken.None);

        Assert.Equal(Path.Combine(_library.MoviesDir, "Origen (2010) [tmdbid-27205]", "Origen (2010) - [1080p].mkv"),
            finished.LocalPath);
        Assert.Equal(30_000, new FileInfo(finished.LocalPath!).Length);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_placed_video_and_its_folder_are_shared_without_running_chmod()
    {
        Video(_temp, "Origen.2010.1080p.mkv", 5_000);
        var job = new DownloadJob
        {
            TaskId = 42, CollectionId = 7, MediaType = "movie", Title = "Origen", Year = 2010, TmdbId = 27205,
            Quality = "1080p", Files = [],
        };

        var finished = await _finisher.FinishAsync(job, _temp, null, CancellationToken.None);

        var all = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
                  UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
        var execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        Assert.Equal(all, File.GetUnixFileMode(finished.LocalPath!));
        Assert.Equal(all | execute, File.GetUnixFileMode(Path.GetDirectoryName(finished.LocalPath!)!));
    }
}
