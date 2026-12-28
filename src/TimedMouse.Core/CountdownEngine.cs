namespace TimedMouse.Core;

/// <summary>
/// A single-shot countdown driven by an injectable clock. It owns no UI and no
/// input injection, so its pause/resume/fire rules are deterministic in tests.
/// </summary>
public sealed class CountdownEngine
{
    public static readonly TimeSpan MinimumDuration = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaximumDuration = new(99, 59, 59);

    private readonly Func<DateTimeOffset> _utcNow;
    private TimeSpan _configuredDuration;
    private TimeSpan _totalDuration;
    private TimeSpan _pausedRemaining;
    private DateTimeOffset _deadlineUtc;

    public CountdownEngine(Func<DateTimeOffset>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _configuredDuration = TimeSpan.FromMinutes(5);
        _totalDuration = _configuredDuration;
        _pausedRemaining = _configuredDuration;
    }

    public CountdownState State { get; private set; } = CountdownState.Idle;

    /// <summary>Total completions since this engine was created; never resets implicitly.</summary>
    public int CompletedCount { get; private set; }

    public TimeSpan ConfiguredDuration => _configuredDuration;

    public TimeSpan TotalDuration => _totalDuration;

    public TimeSpan Remaining
    {
        get
        {
            switch (State)
            {
                case CountdownState.Idle:
                    return _configuredDuration;
                case CountdownState.Fired:
                    return TimeSpan.Zero;
                case CountdownState.Paused:
                    return _pausedRemaining;
                case CountdownState.Running:
                    var remaining = _deadlineUtc - _utcNow();
                    return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
                default:
                    return TimeSpan.Zero;
            }
        }
    }

    /// <summary>
    /// Fraction of the ring that should be drawn. Idle and Fired deliberately
    /// return 1: the ring is full before a run and becomes a full success ring.
    /// </summary>
    public double Progress
    {
        get
        {
            if (State is CountdownState.Idle or CountdownState.Fired)
            {
                return 1;
            }

            if (_totalDuration <= TimeSpan.Zero)
            {
                return 0;
            }

            return Math.Clamp(Remaining.TotalMilliseconds / _totalDuration.TotalMilliseconds, 0, 1);
        }
    }

    public event EventHandler? StateChanged;

    public event EventHandler<CountdownCompletedEventArgs>? Completed;

    /// <summary>Changes the configured duration only while idle.</summary>
    public bool TrySetDuration(TimeSpan duration)
    {
        if (State != CountdownState.Idle)
        {
            return false;
        }

        if (!IsValidDuration(duration))
        {
            return false;
        }

        _configuredDuration = duration;
        _totalDuration = duration;
        _pausedRemaining = duration;
        return true;
    }

    /// <summary>Starts a new run, or resumes a paused one.</summary>
    public bool Start()
    {
        if (State == CountdownState.Running || State == CountdownState.Fired)
        {
            return false;
        }

        TimeSpan remaining;
        if (State == CountdownState.Paused)
        {
            remaining = _pausedRemaining;
            if (remaining <= TimeSpan.Zero)
            {
                return false;
            }
        }
        else
        {
            if (!IsValidDuration(_configuredDuration))
            {
                return false;
            }

            remaining = _configuredDuration;
            _totalDuration = _configuredDuration;
        }

        _deadlineUtc = _utcNow() + remaining;
        State = CountdownState.Running;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Pauses a running countdown. If the deadline already passed, fires instead.</summary>
    public bool Pause()
    {
        if (State != CountdownState.Running)
        {
            return false;
        }

        var remaining = _deadlineUtc - _utcNow();
        if (remaining <= TimeSpan.Zero)
        {
            Tick();
            return false;
        }

        _pausedRemaining = remaining;
        State = CountdownState.Paused;
        StateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Stops the current run and restores the configured duration.</summary>
    public void Reset()
    {
        if (State == CountdownState.Idle)
        {
            return;
        }

        State = CountdownState.Idle;
        _totalDuration = _configuredDuration;
        _pausedRemaining = _configuredDuration;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Checks the wall clock. Returns true on the transition to Fired, which
    /// raises StateChanged and then Completed only once.
    /// </summary>
    public bool Tick()
    {
        if (State != CountdownState.Running)
        {
            return false;
        }

        if (_utcNow() < _deadlineUtc)
        {
            return false;
        }

        _pausedRemaining = TimeSpan.Zero;
        State = CountdownState.Fired;
        CompletedCount++;
        StateChanged?.Invoke(this, EventArgs.Empty);
        Completed?.Invoke(this, new CountdownCompletedEventArgs(_totalDuration));
        return true;
    }

    public static bool IsValidDuration(TimeSpan duration)
    {
        return duration >= MinimumDuration && duration <= MaximumDuration;
    }
}
