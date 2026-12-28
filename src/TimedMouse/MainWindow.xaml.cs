using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TimedMouse.Controls;
using TimedMouse.Core;

namespace TimedMouse;

public partial class MainWindow : Window
{
    private readonly CountdownEngine _engine = new();
    private readonly SettingsStore _settingsStore = new();
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _closeDisarmTimer;
    private readonly DispatcherTimer _hintResetTimer;

    private bool _initialized;
    private bool _suppressTextEvents;
    private bool _isClicking;
    private bool _fireFailed;
    private bool _closeArmed;
    private bool _allowClose;
    private bool _isClosing;
    private string? _inputHint;
    private long _lastRenderedSecond = -1;
    private ClickPattern _clickPattern = ClickPattern.Single;

    public MainWindow()
    {
        InitializeComponent();

        _settings = _settingsStore.Load();
        _tickTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(40),
        };
        _tickTimer.Tick += TickTimer_Tick;

        _closeDisarmTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(2600),
        };
        _closeDisarmTimer.Tick += CloseDisarmTimer_Tick;

        _hintResetTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(3200),
        };
        _hintResetTimer.Tick += HintResetTimer_Tick;

        _engine.StateChanged += Engine_StateChanged;
        _engine.Completed += Engine_Completed;

        foreach (var box in TimeBoxes())
        {
            DataObject.AddPastingHandler(box, TimeBox_Pasting);
            box.PreviewMouseLeftButtonDown += TimeBox_PreviewMouseLeftButtonDown;
        }

        ApplySettingsToInputs();
        _initialized = true;
        UpdateView();
    }

    /// <summary>Called when a second launch asks the running widget to show itself.</summary>
    public void BringToFront()
    {
        if (_isClosing)
        {
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        WindowState = WindowState.Normal;
        Topmost = true;
        Activate();
        BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.62, 1.0, TimeSpan.FromMilliseconds(340))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            });
    }

    private IEnumerable<TextBox> TimeBoxes()
    {
        yield return HoursBox;
        yield return MinutesBox;
        yield return SecondsBox;
    }

    private void ApplySettingsToInputs()
    {
        _suppressTextEvents = true;
        HoursBox.Text = _settings.Hours.ToString("00", CultureInfo.InvariantCulture);
        MinutesBox.Text = _settings.Minutes.ToString("00", CultureInfo.InvariantCulture);
        SecondsBox.Text = _settings.Seconds.ToString("00", CultureInfo.InvariantCulture);
        _suppressTextEvents = false;

        _engine.TrySetDuration(_settings.ToDuration());
        _clickPattern = _settings.IsDoubleClick ? ClickPattern.Double : ClickPattern.Single;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        WindowInterop.MakeToolWindow(handle);
        WindowInterop.PlaceWindowOnStartup(handle, _settings.WindowLeftPx, _settings.WindowTopPx);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_engine.State == CountdownState.Idle)
        {
            HoursBox.Focus();
            HoursBox.SelectAll();
        }
    }

    // ---------------------------------------------------------------------
    // Countdown events and click firing
    // ---------------------------------------------------------------------

    private void Engine_StateChanged(object? sender, EventArgs e)
    {
        if (_engine.State == CountdownState.Running)
        {
            _lastRenderedSecond = -1;
            _tickTimer.Start();
        }
        else
        {
            _tickTimer.Stop();
        }

        if (_closeArmed)
        {
            _closeArmed = false;
            _closeDisarmTimer.Stop();
        }

        if (_engine.State == CountdownState.Idle)
        {
            _fireFailed = false;
            _inputHint = null;
            _hintResetTimer.Stop();
        }
        else if (_engine.State == CountdownState.Fired)
        {
            _fireFailed = false;
        }

        UpdateView();
    }

    private void TickTimer_Tick(object? sender, EventArgs e)
    {
        if (_engine.State != CountdownState.Running)
        {
            _tickTimer.Stop();
            return;
        }

        if (_engine.Tick())
        {
            // The transition to Fired updated the UI and started the click.
            return;
        }

        UpdateRunningReadout();
    }

    private void UpdateRunningReadout()
    {
        var remaining = _engine.Remaining;
        var displaySeconds = CountdownText.DisplaySeconds(remaining);
        if (displaySeconds != _lastRenderedSecond)
        {
            _lastRenderedSecond = displaySeconds;
            TimeText.Text = CountdownText.Format(remaining);
        }

        Reticle.Progress = _engine.Progress;
    }

    private async void Engine_Completed(object? sender, CountdownCompletedEventArgs e)
    {
        if (_isClicking || _isClosing)
        {
            return;
        }

        _isClicking = true;
        _fireFailed = false;
        _inputHint = null;
        _hintResetTimer.Stop();
        UpdateView();

        var handle = new WindowInteropHelper(this).Handle;
        var success = false;

        try
        {
            var point = GetTargetScreenPoint();

            // Let the click fall through our own transparent window so the
            // window beneath the reticle receives it.
            WindowInterop.SetClickThrough(handle, enabled: true);
            await Task.Delay(48);

            success = await Task.Run(() =>
            {
                try
                {
                    return NativeInput.ClickAt((int)point.X, (int)point.Y, _clickPattern);
                }
                catch
                {
                    return false;
                }
            });

            await Task.Delay(50);
        }
        catch
        {
            success = false;
        }
        finally
        {
            WindowInterop.SetClickThrough(handle, enabled: false);
            _isClicking = false;
            _fireFailed = !success;

            if (!_isClosing)
            {
                UpdateView();
                if (success)
                {
                    AnimateSuccessPulse();
                }
            }
        }
    }

    private Point GetTargetScreenPoint()
    {
        var localCenter = new Point(ReticleHost.ActualWidth / 2, ReticleHost.ActualHeight / 2);
        var windowPoint = ReticleHost.TranslatePoint(localCenter, this);
        var screenPoint = PointToScreen(windowPoint);
        return new Point(Math.Round(screenPoint.X), Math.Round(screenPoint.Y));
    }

    private void AnimateSuccessPulse()
    {
        var duration = TimeSpan.FromMilliseconds(560);
        var easing = new QuadraticEase { EasingMode = EasingMode.EaseOut };

        PulseScale.ScaleX = 0.86;
        PulseScale.ScaleY = 0.86;
        PulseRing.Opacity = 0.85;
        PulseScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.86, 1.52, duration) { EasingFunction = easing });
        PulseScale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.86, 1.52, duration) { EasingFunction = easing });
        PulseRing.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(0.85, 0, duration) { EasingFunction = easing });
    }

    // ---------------------------------------------------------------------
    // State presentation
    // ---------------------------------------------------------------------

    private void UpdateView()
    {
        if (!_initialized)
        {
            return;
        }

        var state = _engine.State;
        var idle = state == CountdownState.Idle;
        var editable = idle && !_isClicking;

        InputPanel.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        ReadoutPanel.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        HoursBox.IsEnabled = editable;
        MinutesBox.IsEnabled = editable;
        SecondsBox.IsEnabled = editable;

        ResetButton.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        ResetButton.IsEnabled = !_isClicking;
        PrimaryButton.IsEnabled = !_isClicking;
        CloseButton.IsEnabled = !_isClicking;
        ClickModeButton.IsEnabled = editable;

        var accent = GetBrush("AccentBrush");
        var secondary = GetBrush("TextSecondaryBrush");
        var success = GetBrush("SuccessBrush");
        var warning = GetBrush("WarningBrush");
        var danger = GetBrush("DangerBrush");
        var primary = GetBrush("TextPrimaryBrush");
        var ink = GetBrush("InkOnAccentBrush");

        string status;
        string hint;
        string primaryLabel;
        string primaryToolTip;
        string primaryAutomationName;
        Brush statusBrush;
        Brush hintBrush;
        Brush timeBrush;
        ReticleState reticleState;
        PrimaryIcon icon;
        string? hintToolTip = null;

        switch (state)
        {
            case CountdownState.Running:
                status = "计时中";
                statusBrush = accent;
                hint = _clickPattern == ClickPattern.Double
                    ? "倒计时结束将双击 1 次"
                    : "倒计时结束将单击 1 次";
                hintBrush = secondary;
                primaryLabel = "暂停";
                primaryToolTip = "暂停倒计时";
                primaryAutomationName = "暂停倒计时";
                icon = PrimaryIcon.Pause;
                reticleState = ReticleState.Running;
                timeBrush = primary;
                TimeText.Text = CountdownText.Format(_engine.Remaining);
                _lastRenderedSecond = CountdownText.DisplaySeconds(_engine.Remaining);
                break;

            case CountdownState.Paused:
                status = "已暂停";
                statusBrush = warning;
                hint = "已暂停，可拖拽调整位置";
                hintBrush = secondary;
                primaryLabel = "继续";
                primaryToolTip = "继续倒计时";
                primaryAutomationName = "继续倒计时";
                icon = PrimaryIcon.Play;
                reticleState = ReticleState.Paused;
                timeBrush = primary;
                TimeText.Text = CountdownText.Format(_engine.Remaining);
                break;

            case CountdownState.Fired:
                primaryLabel = "再来一次";
                primaryToolTip = "按相同时长再来一次";
                primaryAutomationName = "再来一次";
                icon = PrimaryIcon.Replay;
                TimeText.Text = "00:00:00";

                if (_isClicking)
                {
                    status = "点按中";
                    statusBrush = accent;
                    hint = _clickPattern == ClickPattern.Double
                        ? "正在双击目标位置…"
                        : "正在单击目标位置…";
                    hintBrush = accent;
                    reticleState = ReticleState.Fired;
                    timeBrush = primary;
                }
                else if (_fireFailed)
                {
                    status = "未送达";
                    statusBrush = danger;
                    hint = "未送达，请以管理员身份重试";
                    hintBrush = danger;
                    hintToolTip = "点击未能送达目标。请退出本程序，右键程序图标并选择“以管理员身份运行”后重试。";
                    reticleState = ReticleState.Error;
                    timeBrush = danger;
                }
                else
                {
                    status = "已点按";
                    statusBrush = success;
                    hint = _clickPattern == ClickPattern.Double
                        ? "已在目标位置双击 1 次"
                        : "已在目标位置单击 1 次";
                    hintBrush = success;
                    reticleState = ReticleState.Fired;
                    timeBrush = success;
                }

                break;

            default:
                status = "待命";
                statusBrush = accent;
                hint = _inputHint ?? "拖到目标位置，再开始";
                hintBrush = _inputHint is not null ? danger : secondary;
                primaryLabel = "开始";
                primaryToolTip = "开始倒计时 (Enter)";
                primaryAutomationName = "开始倒计时";
                icon = PrimaryIcon.Play;
                reticleState = ReticleState.Idle;
                timeBrush = primary;
                break;
        }

        Reticle.Progress = _engine.Progress;
        Reticle.State = reticleState;
        TimeText.Foreground = timeBrush;
        StatusText.Text = status;
        StatusDot.Fill = statusBrush;

        var singleSelected = _clickPattern == ClickPattern.Single;
        SingleModeSegment.Background = singleSelected ? accent : Brushes.Transparent;
        SingleModeText.Foreground = singleSelected ? ink : secondary;
        DoubleModeSegment.Background = singleSelected ? Brushes.Transparent : accent;
        DoubleModeText.Foreground = singleSelected ? secondary : ink;

        var modeLabel = singleSelected ? "单点" : "双击";
        var otherModeLabel = singleSelected ? "双击" : "单点";
        ClickModeButton.ToolTip = editable
            ? $"当前为{modeLabel}模式，点击切换为{otherModeLabel}模式"
            : "重置后可切换点击方式";
        System.Windows.Automation.AutomationProperties.SetName(
            ClickModeButton,
            $"点击方式：{modeLabel}。{ClickModeButton.ToolTip}");

        if (_closeArmed)
        {
            hint = "再点一次 × 即可关闭";
            hintBrush = danger;
            hintToolTip = "倒计时正在进行。再次点击右上角关闭按钮即可退出，倒计时将被取消。";
        }

        HintText.Text = hint;
        HintText.Foreground = hintBrush;
        HintText.ToolTip = hintToolTip ?? hint;

        PrimaryButtonText.Text = primaryLabel;
        PrimaryButton.ToolTip = primaryToolTip;
        System.Windows.Automation.AutomationProperties.SetName(PrimaryButton, primaryAutomationName);
        SetPrimaryIcon(icon);

        CloseGlyph.Stroke = _closeArmed ? danger : secondary;
        CloseButton.ToolTip = _closeArmed
            ? "再次点击以关闭"
            : state is CountdownState.Running or CountdownState.Paused
                ? "关闭（计时中需确认）"
                : "关闭";
    }

    private void SetPrimaryIcon(PrimaryIcon icon)
    {
        PlayIcon.Visibility = icon == PrimaryIcon.Play ? Visibility.Visible : Visibility.Collapsed;
        PauseIcon.Visibility = icon == PrimaryIcon.Pause ? Visibility.Visible : Visibility.Collapsed;
        ReplayIcon.Visibility = icon == PrimaryIcon.Replay ? Visibility.Visible : Visibility.Collapsed;
    }

    private Brush GetBrush(string key)
    {
        return (Brush)FindResource(key);
    }

    private enum PrimaryIcon
    {
        Play,
        Pause,
        Replay,
    }

    // ---------------------------------------------------------------------
    // User actions
    // ---------------------------------------------------------------------

    private void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_initialized || _isClicking)
        {
            return;
        }

        switch (_engine.State)
        {
            case CountdownState.Idle:
                StartFromInputs();
                break;
            case CountdownState.Running:
                _engine.Pause();
                break;
            case CountdownState.Paused:
                _engine.Start();
                break;
            case CountdownState.Fired:
                _engine.Reset();
                StartFromInputs();
                break;
        }
    }

    private bool StartFromInputs()
    {
        NormalizeAllInputs();
        var duration = ReadInputDuration();
        if (duration < CountdownEngine.MinimumDuration || duration > CountdownEngine.MaximumDuration)
        {
            _inputHint = "请先设置大于 0 的时长";
            _hintResetTimer.Stop();
            _hintResetTimer.Start();
            UpdateView();
            HoursBox.Focus();
            HoursBox.SelectAll();
            return false;
        }

        _inputHint = null;
        _hintResetTimer.Stop();
        if (!_engine.TrySetDuration(duration) || !_engine.Start())
        {
            _inputHint = "无法开始，请检查时长";
            _hintResetTimer.Stop();
            _hintResetTimer.Start();
            UpdateView();
            return false;
        }

        SaveSettings();
        return true;
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isClicking)
        {
            return;
        }

        _engine.Reset();
        if (_engine.State == CountdownState.Idle)
        {
            HoursBox.Focus();
            HoursBox.SelectAll();
        }
    }

    private void ClickModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_initialized || _isClicking || _engine.State != CountdownState.Idle)
        {
            return;
        }

        _clickPattern = _clickPattern == ClickPattern.Single
            ? ClickPattern.Double
            : ClickPattern.Single;
        SaveSettings();
        UpdateView();
    }

    private void DragSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // DragMove throws when the button is no longer down; nothing to move.
        }

        if (_initialized)
        {
            SaveSettings();
        }

        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isClicking)
        {
            return;
        }

        Close();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose && _engine.State is CountdownState.Running or CountdownState.Paused)
        {
            if (!_closeArmed)
            {
                e.Cancel = true;
                _closeArmed = true;
                _closeDisarmTimer.Stop();
                _closeDisarmTimer.Start();
                UpdateView();
                return;
            }

            // Second deliberate close while armed: let this one through.
            _allowClose = true;
        }

        CleanupBeforeClose();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _isClosing = true;
        _tickTimer.Stop();
        _closeDisarmTimer.Stop();
        _hintResetTimer.Stop();
        _engine.StateChanged -= Engine_StateChanged;
        _engine.Completed -= Engine_Completed;
    }

    private void CleanupBeforeClose()
    {
        _tickTimer.Stop();
        _closeDisarmTimer.Stop();
        _hintResetTimer.Stop();
        SaveSettings();
    }

    private void CloseDisarmTimer_Tick(object? sender, EventArgs e)
    {
        _closeDisarmTimer.Stop();
        _closeArmed = false;
        if (!_isClosing)
        {
            UpdateView();
        }
    }

    private void HintResetTimer_Tick(object? sender, EventArgs e)
    {
        _hintResetTimer.Stop();
        _inputHint = null;
        if (!_isClicking)
        {
            UpdateView();
        }
    }

    private void SaveSettings()
    {
        if (!_initialized)
        {
            return;
        }

        _settings.SetDuration(_engine.ConfiguredDuration);
        _settings.ClickPattern = _clickPattern == ClickPattern.Double ? "double" : "single";
        var handle = new WindowInteropHelper(this).Handle;
        if (WindowInterop.TryGetWindowRect(handle, out var windowRect))
        {
            _settings.WindowLeftPx = windowRect.Left;
            _settings.WindowTopPx = windowRect.Top;
        }

        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Position/duration persistence is a convenience, never a reason
            // to interrupt a countdown or block closing the widget.
        }
    }

    // ---------------------------------------------------------------------
    // Time input handling
    // ---------------------------------------------------------------------

    private void TimeBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            HandleTimeTextChanged(box);
        }
    }

    private void HandleTimeTextChanged(TextBox box)
    {
        if (_suppressTextEvents || !_initialized)
        {
            return;
        }

        var digits = new string(box.Text.Where(IsAsciiDigit).ToArray());
        if (digits.Length > 2)
        {
            digits = digits[..2];
        }

        if (box.Text != digits)
        {
            _suppressTextEvents = true;
            box.Text = digits;
            box.CaretIndex = digits.Length;
            _suppressTextEvents = false;
        }

        if (_engine.State != CountdownState.Idle)
        {
            return;
        }

        CommitInputChange();
    }

    private void CommitInputChange()
    {
        if (_engine.State != CountdownState.Idle)
        {
            return;
        }

        if (TryReadRawInputs(out var hours, out var minutes, out var seconds)
            && minutes < 60
            && seconds < 60)
        {
            var duration = new TimeSpan(hours, minutes, seconds);
            if (duration >= CountdownEngine.MinimumDuration && _engine.TrySetDuration(duration))
            {
                if (_inputHint is not null)
                {
                    _inputHint = null;
                    _hintResetTimer.Stop();
                }
            }
        }

        UpdateView();
    }

    private void TimeBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = e.Text.Any(character => !IsAsciiDigit(character));
    }

    private void TimeBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            PrimaryButton_Click(PrimaryButton, new RoutedEventArgs());
            return;
        }

        if (e.Key is Key.Up or Key.Down)
        {
            e.Handled = true;
            if (_engine.State != CountdownState.Idle)
            {
                return;
            }

            var maximum = ReferenceEquals(box, HoursBox) ? 99 : 59;
            var value = ParseClamped(box.Text, maximum);
            value += e.Key == Key.Up ? 1 : -1;
            if (value > maximum)
            {
                value = 0;
            }
            else if (value < 0)
            {
                value = maximum;
            }

            _suppressTextEvents = true;
            box.Text = value.ToString("00", CultureInfo.InvariantCulture);
            box.SelectAll();
            _suppressTextEvents = false;
            HandleTimeTextChanged(box);
        }
    }

    private void TimeBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_initialized || _engine.State != CountdownState.Idle)
        {
            return;
        }

        if (sender is TextBox box)
        {
            NormalizeBox(box, ReferenceEquals(box, HoursBox) ? 99 : 59);
        }

        CommitInputChange();
        SaveSettings();
    }

    private void TimeBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.SelectAll();
        }
    }

    private void TimeBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox box && !box.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            box.Focus();
            box.SelectAll();
        }
    }

    private void TimeBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox box || !e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            e.CancelCommand();
            return;
        }

        var text = e.DataObject.GetData(DataFormats.UnicodeText) as string ?? string.Empty;
        var digits = new string(text.Where(IsAsciiDigit).ToArray());
        if (digits.Length > 2)
        {
            digits = digits[..2];
        }

        if (digits.Length == 0 || _engine.State != CountdownState.Idle)
        {
            e.CancelCommand();
            return;
        }

        _suppressTextEvents = true;
        box.Text = digits;
        box.CaretIndex = digits.Length;
        box.SelectAll();
        _suppressTextEvents = false;
        HandleTimeTextChanged(box);
        e.CancelCommand();
    }

    private void NormalizeAllInputs()
    {
        NormalizeBox(HoursBox, 99);
        NormalizeBox(MinutesBox, 59);
        NormalizeBox(SecondsBox, 59);
    }

    private void NormalizeBox(TextBox box, int maximum)
    {
        var value = ParseClamped(box.Text, maximum);
        var normalized = value.ToString("00", CultureInfo.InvariantCulture);
        if (box.Text == normalized)
        {
            return;
        }

        _suppressTextEvents = true;
        box.Text = normalized;
        _suppressTextEvents = false;
    }

    private bool TryReadRawInputs(out int hours, out int minutes, out int seconds)
    {
        hours = ParseUnclamped(HoursBox.Text);
        minutes = ParseUnclamped(MinutesBox.Text);
        seconds = ParseUnclamped(SecondsBox.Text);
        return hours >= 0 && minutes >= 0 && seconds >= 0;
    }

    private TimeSpan ReadInputDuration()
    {
        var hours = ParseClamped(HoursBox.Text, 99);
        var minutes = ParseClamped(MinutesBox.Text, 59);
        var seconds = ParseClamped(SecondsBox.Text, 59);
        return new TimeSpan(hours, minutes, seconds);
    }

    private static int ParseClamped(string text, int maximum)
    {
        return Math.Clamp(ParseUnclamped(text), 0, maximum);
    }

    /// <summary>Returns a non-negative integer, or -1 when the field is not numeric.</summary>
    private static int ParseUnclamped(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var value = 0;
        foreach (var character in text)
        {
            if (!IsAsciiDigit(character))
            {
                return -1;
            }

            value = value * 10 + (character - '0');
            if (value > 9999)
            {
                return -1;
            }
        }

        return value;
    }

    private static bool IsAsciiDigit(char character)
    {
        return character is >= '0' and <= '9';
    }
}
