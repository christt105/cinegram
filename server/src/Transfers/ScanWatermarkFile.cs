using System.Globalization;
using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>
/// The highest chat message id a completed backfill pass has seen, kept on disk so the next pass
/// only reads what arrived since. Absent until the first full pass completes.
/// </summary>
public sealed class ScanWatermarkFile
{
    private const string LogTag = "UserMessageBackfill";

    private readonly string _path;

    public ScanWatermarkFile(string path) => _path = path;

    /// <summary>Returns the stored message id, or null when there is none or it cannot be read.</summary>
    public int? Read()
    {
        try
        {
            if (!File.Exists(_path)) return null;

            var raw = File.ReadAllText(_path).Trim();
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0)
                return value;

            Log.Warning($"[{LogTag}] Ignoring unreadable watermark '{raw}' in {_path}.");
            return null;
        }
        catch (Exception ex)
        {
            Log.Warning($"[{LogTag}] Could not read {_path}: {ex.Message}");
            return null;
        }
    }

    public void Write(int messageId)
    {
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(_path));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            File.WriteAllText(_path, messageId.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            Log.Warning($"[{LogTag}] Could not write {_path}: {ex.Message}");
        }
    }
}
