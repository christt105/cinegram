using System.Globalization;
using Cinegram.Infrastructure;

namespace Cinegram.Backups;

/// <summary>
/// Parsing shared by every periodic backup's settings: an interval in hours with a floor, and a
/// retention count. Invalid values fall back to the default with a warning instead of failing
/// the startup.
/// </summary>
public static class BackupEnvironment
{
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromHours(1);

    public static TimeSpan ReadInterval(string? raw, string variable, double defaultHours, string logTag)
    {
        var fallback = TimeSpan.FromHours(defaultHours);
        if (string.IsNullOrWhiteSpace(raw)) return fallback;

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours) || hours <= 0)
        {
            Log.Warning($"[{logTag}] {variable} is not a positive number ('{raw}'), " +
                        $"falling back to {defaultHours} hours.");
            return fallback;
        }

        var interval = TimeSpan.FromHours(hours);
        if (interval >= MinimumInterval) return interval;

        Log.Warning($"[{logTag}] {variable} is below the {MinimumInterval.TotalHours} hour " +
                    "minimum, using the minimum instead.");
        return MinimumInterval;
    }

    public static int ReadRetain(string? raw, string variable, int defaultRetain, string logTag)
    {
        if (string.IsNullOrWhiteSpace(raw)) return defaultRetain;

        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var retain))
            return retain;

        Log.Warning($"[{logTag}] {variable} is not a valid number ('{raw}'), " +
                    $"falling back to {defaultRetain}.");
        return defaultRetain;
    }
}
