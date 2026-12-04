namespace Cinegram.Titles;

/// <summary>
/// How a Jellyfin file was paired with a catalogue collection, from the most certain rule to the
/// least: the collection's local path is the file, the same name and size, a single-file collection
/// of the same episode (or movie) with exactly the same size, or only a file of the same size
/// somewhere else in the title.
/// </summary>
public static class TitleFileMatch
{
    public const string Path = "path";
    public const string Name = "name";
    public const string SizeEpisode = "size_episode";
    public const string SizeTitle = "size_title";
}
