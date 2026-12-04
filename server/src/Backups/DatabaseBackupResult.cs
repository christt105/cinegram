namespace Cinegram.Backups;

/// <summary>A backup set written to disk: its directory and the file names it holds.</summary>
public sealed record DatabaseBackupResult(string Path, IReadOnlyList<string> Files);
