using Cinegram.Jellyfin;
using Cinegram.MediaFiles;

namespace Cinegram.Infrastructure;

/// <summary>
/// Warnings worth seeing right after a start: missing system tools and Jellyfin library paths
/// Cinegram cannot reach. Neither stops anything. Also makes the account session file readable by
/// its owner only (0600).
/// </summary>
public sealed class StartupChecks : SupervisedBackgroundService
{
    private readonly JellyfinSettings _jellyfin;
    private readonly LibraryPaths _library;
    private readonly DataPaths _paths;

    public StartupChecks(JellyfinSettings jellyfin, LibraryPaths library, DataPaths paths)
    {
        _jellyfin = jellyfin;
        _library = library;
        _paths = paths;
    }

    public override string Name => "Startup";

    protected override bool RunsUntilShutdown => false;

    protected override async Task RunAsync(CancellationToken stoppingToken)
    {
        if (!DependencyChecker.CheckExecutables(out var missing))
        {
            Log.Warning($"[Startup] Required system dependencies are missing: {string.Join(", ", missing)}. Make sure they are installed and available in the PATH.");
        }

        RestrictSession();

        await JellyfinPathAudit.RunAsync(_jellyfin, _library, stoppingToken);
    }

    private void RestrictSession()
    {
        try
        {
            if (PrivateFile.Restrict(_paths.UserSession))
                Log.Info($"[Startup] {_paths.UserSession} was not owner-only; its mode is now 0600.");
        }
        catch (Exception ex)
        {
            Log.Warning($"[Startup] Could not make {_paths.UserSession} private: {ex.Message}");
        }
    }
}
