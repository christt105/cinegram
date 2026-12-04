using System.Text;
using System.Text.RegularExpressions;

namespace Cinegram.Transfers;

/// <summary>
/// Reads the percentage 7z prints to stdout under <c>-bsp1</c>. Each update is written as
/// <c>" 45%"</c> (with the current file name after it once files are being extracted) and wiped
/// with backspaces before the next one, so the stream is cut at backspaces, carriage returns
/// and newlines. Text arrives in arbitrary chunks; a token is only read once its end is seen.
/// </summary>
public sealed partial class SevenZipProgressParser
{
    private readonly StringBuilder _token = new();

    /// <summary>Feeds a chunk of output and returns the last percentage completed in it, if any.</summary>
    public int? Feed(ReadOnlySpan<char> chunk)
    {
        int? last = null;
        foreach (var c in chunk)
        {
            if (c is '\b' or '\r' or '\n')
            {
                if (TryRead(_token.ToString()) is { } percent) last = percent;
                _token.Clear();
            }
            else
            {
                _token.Append(c);
            }
        }
        return last;
    }

    private static int? TryRead(string token)
    {
        var match = PercentLine().Match(token);
        return match.Success ? Math.Min(100, int.Parse(match.Groups[1].Value)) : null;
    }

    [GeneratedRegex(@"^\s*(\d{1,3})%")]
    private static partial Regex PercentLine();
}
