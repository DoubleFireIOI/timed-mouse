using System.Text.Json.Serialization;

namespace TimedMouse.Core;

/// <summary>Small JSON-backed user configuration. Defaults are intentionally safe.</summary>
public sealed class AppSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public int Hours { get; set; }

    public int Minutes { get; set; } = 5;

    public int Seconds { get; set; }

    /// <summary>"single" or "double"; unknown values safely normalize to single.</summary>
    public string ClickPattern { get; set; } = "single";

    [JsonIgnore]
    public bool IsDoubleClick =>
        string.Equals(ClickPattern, "double", StringComparison.OrdinalIgnoreCase);

    /// <summary>Physical screen pixel coordinate of the window's left edge.</summary>
    public int? WindowLeftPx { get; set; }

    /// <summary>Physical screen pixel coordinate of the window's top edge.</summary>
    public int? WindowTopPx { get; set; }

    public TimeSpan ToDuration()
    {
        return new TimeSpan(Hours, Minutes, Seconds);
    }

    public void SetDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        if (duration > CountdownEngine.MaximumDuration)
        {
            duration = CountdownEngine.MaximumDuration;
        }

        Hours = duration.Days * 24 + duration.Hours;
        Minutes = duration.Minutes;
        Seconds = duration.Seconds;
    }

    /// <summary>Clamps every field and falls back to 00:05:00 if nothing is set.</summary>
    public void Normalize()
    {
        Version = CurrentVersion;
        Hours = Math.Clamp(Hours, 0, 99);
        Minutes = Math.Clamp(Minutes, 0, 59);
        Seconds = Math.Clamp(Seconds, 0, 59);
        ClickPattern = IsDoubleClick ? "double" : "single";

        if (Hours == 0 && Minutes == 0 && Seconds == 0)
        {
            Minutes = 5;
        }
    }
}
