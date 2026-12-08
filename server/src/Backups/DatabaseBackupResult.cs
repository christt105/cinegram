namespace Cinegram.Backups;

/// <summary>
/// A backup set written to disk: its directory, the file names it holds and why any of the optional
/// files is missing from it.
/// </summary>
public sealed record DatabaseBackupResult(string Path, IReadOnlyList<string> Files, IReadOnlyList<string> Problems)
{
    public bool IsComplete => Problems.Count == 0;
}
