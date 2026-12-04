namespace Cinegram.Versions;

/// <summary>
/// Which seasons to download and with which version each. <see cref="Season"/> limits the plan to
/// one season; a season missing from <see cref="Versions"/> uses its first version in default order.
/// </summary>
public sealed record VersionSelection(int? Season, IReadOnlyDictionary<int, string> Versions, bool FillGaps);
