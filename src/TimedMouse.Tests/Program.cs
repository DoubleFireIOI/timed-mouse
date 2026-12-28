using System.Text.Json;
using TimedMouse.Core;

namespace TimedMouse.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine("TimedMouse.Core self tests");
        Console.WriteLine("==========================");

        Run("formats countdowns with ceiling semantics", TestFormatting);
        Run("rejects durations outside 1s..99:59:59", TestDurationValidation);
        Run("starts from idle and counts down from the wall clock", TestStartAndCountdown);
        Run("fires exactly once at the deadline", TestFiresExactlyOnce);
        Run("pause freezes remaining time and resume continues", TestPauseAndResume);
        Run("reset stops a run and restores the configured duration", TestReset);
        Run("pause at/past the deadline fires instead of pausing", TestPauseAtDeadlineFires);
        Run("a fired run cannot restart until reset", TestFiredRequiresReset);
        Run("settings normalization and duration round-trip", TestSettingsNormalization);
        Run("click pattern defaults, normalization and unknown-value fallback", TestClickPatternSettings);
        Run("settings JSON round-trip and corrupt-file fallback", TestSettingsStorage);

        Console.WriteLine();
        Console.WriteLine($"Passed: {_passed}, Failed: {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static void TestFormatting()
    {
        Equal("00:00:00", CountdownText.Format(TimeSpan.Zero), "zero");
        Equal("00:00:05", CountdownText.Format(TimeSpan.FromSeconds(5)), "exact 5s");
        Equal("00:00:05", CountdownText.Format(TimeSpan.FromMilliseconds(4001)), "ceil 4.001s");
        Equal("00:00:04", CountdownText.Format(TimeSpan.FromSeconds(4)), "exact 4s");
        Equal("00:00:01", CountdownText.Format(TimeSpan.FromTicks(1)), "positive sub-second remainder");
        Equal("01:00:00", CountdownText.Format(new TimeSpan(0, 59, 59) + TimeSpan.FromMilliseconds(200)), "minute carry");
        Equal("99:59:59", CountdownText.Format(CountdownEngine.MaximumDuration), "maximum");
        Equal("00:00:00", CountdownText.Format(TimeSpan.FromSeconds(-3)), "negative clamps to zero");
    }

    private static void TestDurationValidation()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);

        False(engine.TrySetDuration(TimeSpan.Zero), "zero duration must be rejected");
        False(engine.TrySetDuration(TimeSpan.FromMilliseconds(999)), "sub-second duration must be rejected");
        True(engine.TrySetDuration(TimeSpan.FromSeconds(1)), "one second must be accepted");
        True(engine.TrySetDuration(CountdownEngine.MaximumDuration), "maximum duration must be accepted");
        False(engine.TrySetDuration(TimeSpan.FromDays(5)), "over-maximum duration must be rejected");
        Equal(CountdownEngine.MaximumDuration, engine.ConfiguredDuration, "rejected values must not replace the configuration");

        True(engine.TrySetDuration(TimeSpan.FromSeconds(3)), "set three seconds");
        True(engine.Start(), "start");
        False(engine.TrySetDuration(TimeSpan.FromSeconds(9)), "duration is locked while running");
        Equal(TimeSpan.FromSeconds(3), engine.ConfiguredDuration, "locked configured duration");
    }

    private static void TestStartAndCountdown()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);
        True(engine.TrySetDuration(TimeSpan.FromSeconds(10)), "set duration");

        Equal(CountdownState.Idle, engine.State, "initial state");
        Equal(TimeSpan.FromSeconds(10), engine.Remaining, "idle remaining");
        Equal(1.0, engine.Progress, "idle ring is full");

        True(engine.Start(), "start");
        Equal(CountdownState.Running, engine.State, "running state");
        Equal(TimeSpan.FromSeconds(10), engine.Remaining, "start remaining");
        Near(1.0, engine.Progress, "initial progress");

        clock.Advance(TimeSpan.FromSeconds(2.5));
        Equal(TimeSpan.FromSeconds(7.5), engine.Remaining, "remaining after 2.5s");
        Equal("00:00:08", CountdownText.Format(engine.Remaining), "display rounds up");
        Near(0.75, engine.Progress, "progress after 2.5s");
        False(engine.Tick(), "not due yet");
        Equal(0, engine.CompletedCount, "no completion before deadline");
    }

    private static void TestFiresExactlyOnce()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);
        engine.TrySetDuration(TimeSpan.FromSeconds(3));
        var changes = 0;
        engine.StateChanged += (_, _) => changes++;
        engine.Start();
        var changesAfterStart = changes;

        clock.Advance(TimeSpan.FromSeconds(2.999));
        False(engine.Tick(), "one millisecond early");
        Equal(0, engine.CompletedCount, "not fired early");

        clock.Advance(TimeSpan.FromMilliseconds(1));
        True(engine.Tick(), "fires at the deadline");
        Equal(CountdownState.Fired, engine.State, "fired state");
        Equal(1, engine.CompletedCount, "one completion event");
        Equal(TimeSpan.Zero, engine.Remaining, "fired remaining");
        Equal(1.0, engine.Progress, "success ring is full");
        Equal(1, changes - changesAfterStart, "one state transition at deadline");
        Equal(TimeSpan.FromSeconds(3), engine.TotalDuration, "total duration retained");

        clock.Advance(TimeSpan.FromHours(2));
        False(engine.Tick(), "tick after firing must be inert");
        False(engine.Tick(), "repeated tick must be inert");
        Equal(1, engine.CompletedCount, "completion must never repeat");
    }

    private static void TestPauseAndResume()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);
        engine.TrySetDuration(TimeSpan.FromSeconds(8));
        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(3));

        True(engine.Pause(), "pause");
        Equal(CountdownState.Paused, engine.State, "paused state");
        Equal(TimeSpan.FromSeconds(5), engine.Remaining, "remaining at pause");
        var pausedProgress = engine.Progress;

        clock.Advance(TimeSpan.FromMinutes(10));
        Equal(TimeSpan.FromSeconds(5), engine.Remaining, "paused time must not elapse");
        Near(pausedProgress, engine.Progress, "paused progress must not move");
        False(engine.Tick(), "tick while paused is inert");
        Equal(0, engine.CompletedCount, "paused run must not fire");
        False(engine.TrySetDuration(TimeSpan.FromSeconds(20)), "duration locked while paused");

        True(engine.Start(), "resume");
        Equal(CountdownState.Running, engine.State, "resumed state");
        clock.Advance(TimeSpan.FromSeconds(4));
        Equal(TimeSpan.FromSeconds(1), engine.Remaining, "remaining after resume");
        False(engine.Tick(), "not due after resume");

        clock.Advance(TimeSpan.FromSeconds(1));
        True(engine.Tick(), "fires after resumed deadline");
        Equal(1, engine.CompletedCount, "one completion after pause/resume");
    }

    private static void TestReset()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);
        engine.TrySetDuration(TimeSpan.FromSeconds(6));
        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(2));
        engine.Pause();
        engine.Reset();
        Equal(CountdownState.Idle, engine.State, "reset state");
        Equal(TimeSpan.FromSeconds(6), engine.Remaining, "configured duration restored");
        Equal(1.0, engine.Progress, "idle ring restored");
        clock.Advance(TimeSpan.FromHours(1));
        False(engine.Tick(), "reset run must not fire");
        Equal(0, engine.CompletedCount, "no completion after reset");
        True(engine.Start(), "can start again after reset");

        engine.Reset();
        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(6));
        True(engine.Tick(), "new run fires");
        Equal(1, engine.CompletedCount, "new run completes once");
    }

    private static void TestPauseAtDeadlineFires()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);
        engine.TrySetDuration(TimeSpan.FromSeconds(2));
        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(2));

        False(engine.Pause(), "pause at deadline must fail");
        Equal(CountdownState.Fired, engine.State, "deadline wins over pause");
        Equal(1, engine.CompletedCount, "fires exactly once");
    }

    private static void TestFiredRequiresReset()
    {
        var clock = new FakeClock();
        var engine = new CountdownEngine(() => clock.UtcNow);
        engine.TrySetDuration(TimeSpan.FromSeconds(1));
        engine.Start();
        clock.Advance(TimeSpan.FromSeconds(1));
        engine.Tick();
        False(engine.Start(), "fired engine must not start without reset");
        Equal(1, engine.CompletedCount, "still one completion");
        engine.Reset();
        True(engine.Start(), "starts again after explicit reset");
        Equal(CountdownState.Running, engine.State, "running again");
    }

    private static void TestSettingsNormalization()
    {
        var settings = new AppSettings
        {
            Hours = -3,
            Minutes = 75,
            Seconds = 99,
            Version = 99,
        };
        settings.Normalize();
        Equal(0, settings.Hours, "hours clamp");
        Equal(59, settings.Minutes, "minutes clamp");
        Equal(59, settings.Seconds, "seconds clamp");
        Equal(AppSettings.CurrentVersion, settings.Version, "version set");

        var zero = new AppSettings { Hours = 0, Minutes = 0, Seconds = 0 };
        zero.Normalize();
        Equal(new TimeSpan(0, 5, 0), zero.ToDuration(), "all-zero falls back to five minutes");

        var roundTrip = new AppSettings();
        roundTrip.SetDuration(new TimeSpan(7, 8, 9));
        Equal(7, roundTrip.Hours, "hours from duration");
        Equal(8, roundTrip.Minutes, "minutes from duration");
        Equal(9, roundTrip.Seconds, "seconds from duration");
        Equal(new TimeSpan(7, 8, 9), roundTrip.ToDuration(), "duration round-trip");

        roundTrip.SetDuration(TimeSpan.FromDays(10));
        Equal(CountdownEngine.MaximumDuration, roundTrip.ToDuration(), "duration capped at maximum");
    }

    private static void TestSettingsStorage()
    {
        var directory = Path.Combine(Path.GetTempPath(), "TimedMouseTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(directory);
            var missing = store.Load();
            Equal(new TimeSpan(0, 5, 0), missing.ToDuration(), "missing file uses defaults");

            var settings = new AppSettings
            {
                Hours = 1,
                Minutes = 23,
                Seconds = 45,
                WindowLeftPx = -320,
                WindowTopPx = 88,
                ClickPattern = "double",
            };
            store.Save(settings);
            True(File.Exists(store.FilePath), "settings file written");
            False(
                File.ReadAllText(store.FilePath).Contains("isDoubleClick", StringComparison.OrdinalIgnoreCase),
                "derived double-click flag must not be persisted");
            var loaded = store.Load();
            Equal(1, loaded.Hours, "loaded hours");
            Equal(23, loaded.Minutes, "loaded minutes");
            Equal(45, loaded.Seconds, "loaded seconds");
            Equal(-320, loaded.WindowLeftPx, "loaded left pixel");
            Equal(88, loaded.WindowTopPx, "loaded top pixel");
            Equal("double", loaded.ClickPattern, "loaded click pattern");
            True(loaded.IsDoubleClick, "loaded double-click flag");
            False(File.Exists(store.FilePath + ".tmp"), "temporary file cleaned up");

            File.WriteAllText(store.FilePath, "{ this is not json");
            var recovered = store.Load();
            Equal(new TimeSpan(0, 5, 0), recovered.ToDuration(), "corrupt file falls back to defaults");
            Equal<int?>(null, recovered.WindowLeftPx, "corrupt file does not keep a bogus position");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static void TestClickPatternSettings()
    {
        var defaults = new AppSettings();
        Equal("single", defaults.ClickPattern, "new settings default to single click");
        False(defaults.IsDoubleClick, "new settings are not double click");

        var configured = new AppSettings { ClickPattern = "DoUbLe" };
        configured.Normalize();
        Equal("double", configured.ClickPattern, "double click normalizes case");
        True(configured.IsDoubleClick, "double click flag after normalization");

        var unknown = new AppSettings { ClickPattern = "triple" };
        unknown.Normalize();
        Equal("single", unknown.ClickPattern, "unknown pattern falls back to single");
        False(unknown.IsDoubleClick, "unknown pattern is not double click");

        var nullPattern = new AppSettings { ClickPattern = null! };
        nullPattern.Normalize();
        Equal("single", nullPattern.ClickPattern, "null pattern falls back to single");

        var legacyJson = JsonSerializer.Deserialize<AppSettings>(
            "{\"hours\":1,\"minutes\":2,\"seconds\":3}",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        True(legacyJson is not null, "legacy JSON without clickPattern still deserializes");
        legacyJson!.Normalize();
        Equal("single", legacyJson.ClickPattern, "legacy config defaults to single click");
        Equal(new TimeSpan(1, 2, 3), legacyJson.ToDuration(), "legacy duration remains intact");
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"  PASS  {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  FAIL  {name}");
            Console.WriteLine($"        {ex.Message}");
        }
    }

    private static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException("Expected true: " + message);
        }
    }

    private static void False(bool condition, string message)
    {
        if (condition)
        {
            throw new InvalidOperationException("Expected false: " + message);
        }
    }

    private static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
        }
    }

    private static void Near(double expected, double actual, string message, double tolerance = 1e-9)
    {
        if (Math.Abs(expected - actual) > tolerance)
        {
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
        }
    }

    private sealed class FakeClock
    {
        public DateTimeOffset UtcNow { get; private set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan duration)
        {
            UtcNow += duration;
        }
    }
}
