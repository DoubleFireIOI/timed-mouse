namespace TimedMouse.Core;

/// <summary>Lifecycle of a single-shot countdown click.</summary>
public enum CountdownState
{
    Idle,
    Running,
    Paused,
    Fired,
}

/// <summary>Raised exactly once when a running countdown reaches zero.</summary>
public sealed class CountdownCompletedEventArgs : EventArgs
{
    public CountdownCompletedEventArgs(TimeSpan totalDuration)
    {
        TotalDuration = totalDuration;
    }

    public TimeSpan TotalDuration { get; }
}
