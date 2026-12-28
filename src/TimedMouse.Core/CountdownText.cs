using System.Globalization;

namespace TimedMouse.Core;

public static class CountdownText
{
    /// <summary>
    /// Rounds sub-second remainders up so a fresh 5-second countdown reads
    /// 00:00:05 rather than dropping to 4 on the first frame.
    /// </summary>
    public static long DisplaySeconds(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
        {
            return 0;
        }

        return (remaining.Ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
    }

    public static string Format(TimeSpan remaining)
    {
        var totalSeconds = DisplaySeconds(remaining);
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds % 3600 / 60;
        var seconds = totalSeconds % 60;
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0:00}:{1:00}:{2:00}",
            hours,
            minutes,
            seconds);
    }
}
