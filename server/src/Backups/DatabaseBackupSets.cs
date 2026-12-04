using System.Globalization;
using System.Text.RegularExpressions;

namespace Cinegram.Backups;

/// <summary>
/// The naming of the backup sets in the destination directory, and the only entries this feature
/// ever deletes there: directories whose name matches <see cref="Name"/> or
/// <see cref="TemporaryName"/> exactly. Anything else in the folder is left alone.
/// </summary>
public static partial class DatabaseBackupSets
{
    private const string Stamp = "yyyyMMdd-HHmmss";

    public static string Name(DateTime utc) =>
        $"cinegram-{utc.ToString(Stamp, CultureInfo.InvariantCulture)}";

    /// <summary>Where a set is written before it is renamed into place, in the same directory so
    /// the rename is atomic.</summary>
    public static string TemporaryName(DateTime utc) => $".{Name(utc)}.tmp";

    public static bool IsSet(string name) => SetPattern().IsMatch(name);

    public static bool IsTemporary(string name) => TemporaryPattern().IsMatch(name);

    /// <summary>The complete sets in <paramref name="directory"/>, oldest first.</summary>
    public static IReadOnlyList<string> List(string directory) =>
        OwnDirectories(directory, IsSet).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Deletes the oldest sets beyond the most recent <paramref name="retain"/>, through
    /// <see cref="BackupRetention"/>; a non-positive count keeps every set. Returns the names deleted.
    /// </summary>
    public static IReadOnlyList<string> Prune(string directory, int retain)
    {
        var (_, toDelete) = BackupRetention.Apply(List(directory), retain);
        foreach (var name in toDelete)
            Directory.Delete(Path.Combine(directory, name), recursive: true);

        return toDelete;
    }

    /// <summary>Deletes what a run interrupted before its rename (a crash or a restart) left
    /// behind. Returns the names deleted.</summary>
    public static IReadOnlyList<string> DeleteTemporary(string directory)
    {
        var leftovers = OwnDirectories(directory, IsTemporary).ToList();
        foreach (var name in leftovers)
            Directory.Delete(Path.Combine(directory, name), recursive: true);

        return leftovers;
    }

    private static IEnumerable<string> OwnDirectories(string directory, Func<string, bool> matches) =>
        !Directory.Exists(directory)
            ? []
            : new DirectoryInfo(directory).EnumerateDirectories()
            .Where(d => !d.Attributes.HasFlag(FileAttributes.ReparsePoint) && matches(d.Name))
            .Select(d => d.Name);

    [GeneratedRegex(@"^cinegram-\d{8}-\d{6}$")]
    private static partial Regex SetPattern();

    [GeneratedRegex(@"^\.cinegram-\d{8}-\d{6}\.tmp$")]
    private static partial Regex TemporaryPattern();
}
