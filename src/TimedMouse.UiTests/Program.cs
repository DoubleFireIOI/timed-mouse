using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TimedMouse.UiTests;

internal static class Program
{
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint InputMouse = 0;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;
    private static readonly nint HwndTopmost = new(-1);

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var previewsDirectory = GetOption(args, "--previews")
            ?? Path.Combine(AppContext.BaseDirectory, "previews");
        Directory.CreateDirectory(previewsDirectory);
        var geometryOnly = args.Contains("--geometry", StringComparer.Ordinal);

        var application = new TimedMouse.App();
        application.InitializeComponent();
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        SynchronizationContext.SetSynchronizationContext(
            new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

        var exitCode = 1;
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                exitCode = await new UiTestSession(previewsDirectory, geometryOnly).RunAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine("FATAL  " + ex);
                exitCode = 1;
            }
            finally
            {
                frame.Continue = false;
            }
        }));
        Dispatcher.PushFrame(frame);
        return exitCode;
    }

    private static string? GetOption(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private sealed class UiTestSession
    {
        private readonly string _previewsDirectory;
        private readonly string _settingsDirectory;
        private readonly string _settingsFile;
        private readonly bool _geometryOnly;

        private TargetWindow? _target;
        private MainWindow? _widget;
        private TextBox _hoursBox = null!;
        private TextBox _minutesBox = null!;
        private TextBox _secondsBox = null!;
        private Button _primaryButton = null!;
        private Button _resetButton = null!;
        private Button _closeButton = null!;
        private Button _clickModeButton = null!;
        private Border _singleModeSegment = null!;
        private Border _doubleModeSegment = null!;
        private TextBlock _statusText = null!;
        private TextBlock _hintText = null!;
        private TextBlock _timeText = null!;
        private Grid _inputPanel = null!;
        private Grid _readoutPanel = null!;
        private FrameworkElement _reticleHost = null!;

        private NativePoint _originalCursor;
        private bool _hasOriginalCursor;
        private int _passed;
        private int _failed;

        public UiTestSession(string previewsDirectory, bool geometryOnly)
        {
            _previewsDirectory = previewsDirectory;
            _geometryOnly = geometryOnly;
            _settingsDirectory = Path.Combine(
                Path.GetTempPath(),
                "TimedMouseUiTests-" + Guid.NewGuid().ToString("N"));
            _settingsFile = Path.Combine(_settingsDirectory, "settings.json");
        }

        public async Task<int> RunAsync()
        {
            Console.WriteLine("TimedMouse UI and input integration tests");
            Console.WriteLine("=========================================");
            _hasOriginalCursor = GetCursorPos(out _originalCursor);
            Directory.CreateDirectory(_settingsDirectory);
            File.WriteAllText(
                _settingsFile,
                "{\"version\":1,\"hours\":0,\"minutes\":0,\"seconds\":2}");
            Environment.SetEnvironmentVariable("TIMEDMOUSE_SETTINGS_DIR", _settingsDirectory);

            try
            {
                await SetUpWindowsAsync();
                if (_geometryOnly)
                {
                    await PrintGeometryAsync();
                    return 0;
                }

                await RunScenarioAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine("FATAL  " + ex);
                _failed++;
            }
            finally
            {
                await CleanUpAsync();
            }

            Console.WriteLine();
            Console.WriteLine($"Passed: {_passed}, Failed: {_failed}");
            return _failed == 0 ? 0 : 1;
        }

        private async Task SetUpWindowsAsync()
        {
            _target = new TargetWindow();
            _target.Show();
            await PauseAsync(100);

            var workArea = GetPrimaryWorkArea();
            var targetDpi = VisualTreeHelper.GetDpi(_target);
            _target.Width = Math.Min(840, Math.Max(680, workArea.Width / targetDpi.DpiScaleX - 100));
            _target.Height = Math.Max(520, Math.Min(640, workArea.Height / targetDpi.DpiScaleY - 80));
            await PauseAsync(80);
            CenterWindowInWorkArea(_target, workArea, HwndTopmost);
            await PauseAsync(100);
            _target.Activate();
            await PauseAsync(80);

            _widget = new MainWindow();
            _widget.Show();
            _widget.Activate();
            await PauseAsync(300);
            _widget.Topmost = true;
            _widget.Activate();
            await PauseAsync(80);

            _hoursBox = Find<TextBox>("HoursBox");
            _minutesBox = Find<TextBox>("MinutesBox");
            _secondsBox = Find<TextBox>("SecondsBox");
            _primaryButton = Find<Button>("PrimaryButton");
            _resetButton = Find<Button>("ResetButton");
            _closeButton = Find<Button>("CloseButton");
            _clickModeButton = Find<Button>("ClickModeButton");
            _singleModeSegment = Find<Border>("SingleModeSegment");
            _doubleModeSegment = Find<Border>("DoubleModeSegment");
            _statusText = Find<TextBlock>("StatusText");
            _hintText = Find<TextBlock>("HintText");
            _timeText = Find<TextBlock>("TimeText");
            _inputPanel = Find<Grid>("InputPanel");
            _readoutPanel = Find<Grid>("ReadoutPanel");
            _reticleHost = Find<FrameworkElement>("ReticleHost");
        }

        private async Task CheckDefaultPlacementAsync()
        {
            await PauseAsync(80);
            var rect = GetWindowRect(_widget!);
            var workArea = GetPrimaryWorkArea();
            var fullyInside = rect.Left >= workArea.Left
                && rect.Top >= workArea.Top
                && rect.Right <= workArea.Right
                && rect.Bottom <= workArea.Bottom;
            Expect(
                fullyInside,
                $"首次启动的组件完整位于主屏工作区内（窗口 {rect.Left},{rect.Top} {rect.Width}x{rect.Height}px；工作区 {workArea.Left},{workArea.Top} {workArea.Width}x{workArea.Height}px）");
        }

        private async Task PrintGeometryAsync()
        {
            var workArea = GetPrimaryWorkArea();
            var widgetDpi = VisualTreeHelper.GetDpi(_widget!);
            var targetDpi = VisualTreeHelper.GetDpi(_target!);
            var targetOrigin = _target!.PointToScreen(new Point(0, 0));
            var widgetOrigin = _widget!.PointToScreen(new Point(0, 0));
            var widgetCorner = _widget.PointToScreen(new Point(_widget.ActualWidth, _widget.ActualHeight));
            Console.WriteLine(
                $"Native primary work area = {workArea.Left},{workArea.Top} {workArea.Width}x{workArea.Height}px");
            Console.WriteLine(
                $"Widget DPI = {widgetDpi.PixelsPerInchX:0.##} (scale {widgetDpi.DpiScaleX:0.###}); Target DPI = {targetDpi.PixelsPerInchX:0.##} (scale {targetDpi.DpiScaleX:0.###})");
            Console.WriteLine(
                $"Widget Left/Top = {_widget.Left:0.##},{_widget.Top:0.##}; Actual = {_widget.ActualWidth:0.##}x{_widget.ActualHeight:0.##}");
            Console.WriteLine(
                $"Widget origin px = {widgetOrigin.X:0.##},{widgetOrigin.Y:0.##}; bottom-right px = {widgetCorner.X:0.##},{widgetCorner.Y:0.##}; size px = {widgetCorner.X - widgetOrigin.X:0.##}x{widgetCorner.Y - widgetOrigin.Y:0.##}");
            Console.WriteLine(
                $"Target Left/Top = {_target.Left:0.##},{_target.Top:0.##}; Actual = {_target.ActualWidth:0.##}x{_target.ActualHeight:0.##}");
            Console.WriteLine(
                $"Target origin px = {targetOrigin.X:0.##},{targetOrigin.Y:0.##}; button center px = {GetTargetPoint().X:0.##},{GetTargetPoint().Y:0.##}");
            Console.WriteLine(
                $"Reticle center px = {GetReticlePoint().X:0.##},{GetReticlePoint().Y:0.##}");
            await PauseAsync(80);
        }

        private async Task RunScenarioAsync()
        {
            Expect(_target is not null && _widget is not null, "测试目标与悬浮组件均已创建");
            Expect(
                _hoursBox.Text == "00" && _minutesBox.Text == "00" && _secondsBox.Text == "02",
                $"启动时加载并显示小时/分钟/秒初始值（实际 {_hoursBox.Text}:{_minutesBox.Text}:{_secondsBox.Text}）");
            Expect(_inputPanel.Visibility == Visibility.Visible, "待命状态显示时长编辑区");
            Expect(
                AutomationName(_clickModeButton).Contains("单点", StringComparison.Ordinal)
                && _clickModeButton.IsEnabled,
                "启动时点击方式默认为可切换的单点模式");
            await CheckDefaultPlacementAsync();

            var placed = await PlaceWidgetOnTargetAsync();
            Expect(placed, "准星中心与测试按钮中心的物理像素对齐");
            Expect(await IsWidgetActuallyOnTopAsync(), "悬浮组件卡片位于测试目标窗口之上");
            await CaptureAsync("01-idle");

            await TestZeroDurationAsync();
            await TestCountdownLifecycleAsync();
            await TestReplayResetAndDragAsync();
            await TestDoubleClickModeAsync();
            await TestCloseConfirmationAsync();
        }

        private async Task TestZeroDurationAsync()
        {
            Console.WriteLine();
            Console.WriteLine("-- 时长校验 --");

            SetInputs("00", "00", "00");
            await PauseAsync(80);
            RaiseClick(_primaryButton);
            await PauseAsync(100);

            Expect(_statusText.Text == "待命", "零时长不会启动倒计时");
            Expect(_hintText.Text.Contains("大于 0", StringComparison.Ordinal), "零时长给出明确的修正提示");
            Expect(_target!.Hits.Count == 0, "零时长不会产生任何点击");
            await CaptureAsync("06-input-error");

            SetInputs("00", "00", "04");
            await PauseAsync(80);
            Expect(_hintText.Text == "拖到目标位置，再开始", "输入有效时长后校验提示自动消失");
            Expect(_inputPanel.Visibility == Visibility.Visible, "修正时长后仍可继续编辑");
        }

        private async Task TestCountdownLifecycleAsync()
        {
            Console.WriteLine();
            Console.WriteLine("-- 倒计时、暂停/继续与真实点击 --");

            _target!.ResetLog();
            var expectedClickPoint = GetReticlePoint();
            RaiseClick(_primaryButton);
            var running = await WaitForStatusAsync("计时中", 1500);
            Expect(running, "点击开始后进入“计时中”");
            Expect(_inputPanel.Visibility == Visibility.Collapsed, "计时开始后编辑区切换为读秒区");
            Expect(_readoutPanel.Visibility == Visibility.Visible, "计时开始后显示大号倒计时");
            Expect(_resetButton.Visibility == Visibility.Visible, "计时开始后显示重置按钮");
            Expect(!_clickModeButton.IsEnabled, "计时开始后锁定点击方式切换按钮");
            Expect(_hintText.Text == "倒计时结束将单击 1 次", "单点模式提示结束时单击 1 次");

            await PauseAsync(650);
            Expect(_timeText.Text.StartsWith("00:00:0", StringComparison.Ordinal), "读秒按 HH:MM:SS 格式显示");
            await CaptureAsync("02-running");

            RaiseClick(_primaryButton);
            var paused = await WaitForStatusAsync("已暂停", 900);
            Expect(paused, "点击主按钮后进入“已暂停”");
            var pausedReadout = _timeText.Text;
            await CaptureAsync("03-paused");
            await PauseAsync(800);
            Expect(_timeText.Text == pausedReadout, "暂停期间剩余时间保持不变");
            Expect(_target.Hits.Count == 0, "暂停期间没有点击送达目标窗口");

            RaiseClick(_primaryButton);
            var resumed = await WaitForStatusAsync("计时中", 900);
            Expect(resumed, "点击继续后恢复“计时中”");
            var fired = await WaitForStatusAsync("已点按", 6000);
            Expect(fired, "倒计时归零后状态切换为“已点按”");
            await PauseAsync(120);

            Expect(_target.Hits.Count == 1, "目标窗口恰好收到一次真实点击");
            if (_target.Hits.Count > 0)
            {
                var hit = _target.Hits[0];
                Expect(hit.Button == MouseButton.Left, "自动点击使用鼠标左键");
                Expect(hit.ClickCount == 1, "自动点击是单击而非双击");
                Expect(
                    Near(hit.ScreenPoint, expectedClickPoint, 2.0),
                    $"点击落点与准星中心一致（目标 {expectedClickPoint.X:0.0},{expectedClickPoint.Y:0.0}；实际 {hit.ScreenPoint.X:0.0},{hit.ScreenPoint.Y:0.0}）");
            }

            Expect(_timeText.Text == "00:00:00", "触发后读秒归零");
            Expect(_hintText.Text == "已在目标位置单击 1 次", "单点模式触发后给出完成提示");
            Expect(_resetButton.IsEnabled && _primaryButton.IsEnabled, "触发后操作按钮恢复可用");
            await CaptureAsync("04-fired");

            // Render an error-state preview without sending a second click.
            SetFireFailedForPreview(enabled: true);
            await PauseAsync(50);
            await CaptureAsync("05-click-error");
            SetFireFailedForPreview(enabled: false);
            await PauseAsync(50);
            Expect(_statusText.Text == "已点按", "预览用错误状态可恢复为成功状态");

            await PauseAsync(1100);
            Expect(_target.Hits.Count == 1, "触发后不会自动重复点击");
        }

        private async Task TestReplayResetAndDragAsync()
        {
            Console.WriteLine();
            Console.WriteLine("-- 再来一次、重置与真实鼠标拖拽 --");

            RaiseClick(_primaryButton);
            var replayRunning = await WaitForStatusAsync("计时中", 900);
            Expect(replayRunning, "“再来一次”按相同时长重新开始");
            await PauseAsync(150);
            Expect(_target!.Hits.Count == 1, "新一轮开始后的短时间内部没有额外点击");

            RaiseClick(_resetButton);
            var resetIdle = await WaitForStatusAsync("待命", 900);
            Expect(resetIdle, "重置会取消当前倒计时并回到“待命”");
            Expect(_target.Hits.Count == 1, "重置前没有产生第二次点击");
            Expect(_inputPanel.Visibility == Visibility.Visible, "重置后恢复时长编辑区");
            Expect(_resetButton.Visibility == Visibility.Collapsed, "重置后隐藏重置按钮");
            Expect(
                _hoursBox.Text == "00" && _minutesBox.Text == "00" && _secondsBox.Text == "04",
                "重置后保留本轮设定的时长");

            SetInputs("00", "00", "05");
            await PauseAsync(80);
            _widget!.Activate();
            await PauseAsync(200);

            var before = GetWindowRect(_widget);
            var dragStart = _widget.PointToScreen(new Point(148, 38));
            var deltaX = 168;
            var deltaY = 72;
            var dragCompleted = await Task.Run(() => DragWithSystemMouse(
                (int)Math.Round(dragStart.X),
                (int)Math.Round(dragStart.Y),
                deltaX,
                deltaY));
            await PauseAsync(350);
            var after = GetWindowRect(_widget);

            Expect(dragCompleted, "系统级鼠标按下/移动/抬起序列已派发");
            Expect(
                after.Left - before.Left > 80,
                $"按住卡片拖动后窗口向右移动（ΔX={after.Left - before.Left}px）");
            Expect(
                after.Top - before.Top > 30,
                $"按住卡片拖动后窗口向下移动（ΔY={after.Top - before.Top}px）");
            Expect(
                Math.Abs((after.Left - before.Left) - deltaX) <= 8
                && Math.Abs((after.Top - before.Top) - deltaY) <= 8,
                $"窗口位移跟随真实鼠标位移（预期 {deltaX},{deltaY}px；实际 {after.Left - before.Left},{after.Top - before.Top}px）");

            using var savedDocument = JsonDocument.Parse(File.ReadAllText(_settingsFile));
            var savedRoot = savedDocument.RootElement;
            var savedLeft = savedRoot.TryGetProperty("windowLeftPx", out var leftElement)
                ? leftElement.GetInt32()
                : int.MinValue;
            var savedTop = savedRoot.TryGetProperty("windowTopPx", out var topElement)
                ? topElement.GetInt32()
                : int.MinValue;
            Expect(
                savedLeft == after.Left && savedTop == after.Top,
                "拖拽后的物理像素位置已写入配置");

            var placedAgain = await PlaceWidgetOnTargetAsync();
            Expect(placedAgain, "拖动后仍可把准星重新对齐到目标");
        }

        private async Task TestDoubleClickModeAsync()
        {
            Console.WriteLine();
            Console.WriteLine("-- 双击模式切换与真实双击 --");

            Expect(_clickModeButton.IsEnabled, "待命时可以切换点击方式");
            Expect(
                BrushColor(_singleModeSegment.Background) != Colors.Transparent
                && BrushColor(_doubleModeSegment.Background) == Colors.Transparent,
                "单点模式下高亮“单点”段");

            SetInputs("00", "00", "03");
            await PauseAsync(80);
            RaiseClick(_clickModeButton);
            await PauseAsync(120);

            Expect(
                BrushColor(_doubleModeSegment.Background) == Color.FromRgb(0xFF, 0xB3, 0x6B)
                && BrushColor(_singleModeSegment.Background) == Colors.Transparent,
                "点击切换按钮后高亮“双击”段");
            Expect(
                _clickModeButton.ToolTip?.ToString()?.Contains("当前为双击模式", StringComparison.Ordinal) == true
                && AutomationName(_clickModeButton).Contains("点击方式：双击", StringComparison.Ordinal),
                "双击模式提供清晰的可访问名称和切换提示");
            Expect(ReadStringSetting("clickPattern") == "double", "双击模式写入配置文件");

            _target!.ResetLog();
            await CaptureAsync("09-double-idle");
            var expectedClickPoint = GetReticlePoint();
            RaiseClick(_primaryButton);
            var running = await WaitForStatusAsync("计时中", 1500);
            Expect(running, "双击模式下开始倒计时");
            Expect(!_clickModeButton.IsEnabled, "双击模式倒计时中同样锁定切换按钮");
            Expect(_hintText.Text == "倒计时结束将双击 1 次", "双击模式提示结束时双击 1 次");

            var fired = await WaitForStatusAsync("已点按", 6500);
            Expect(fired, "双击模式倒计时结束后状态切换为“已点按”");
            var delivered = await WaitUntilAsync(() => _target.Hits.Count >= 2, 1200);
            Expect(delivered, "目标窗口在双击模式下收到两次点击事件");
            await PauseAsync(250);

            Expect(_target.Hits.Count == 2, "一次双击恰好发送两次点击，没有第三次");
            if (_target.Hits.Count >= 2)
            {
                var first = _target.Hits[0];
                var second = _target.Hits[1];
                Expect(
                    first.Button == MouseButton.Left && second.Button == MouseButton.Left,
                    "双击模式的两次点击都使用鼠标左键");
                Expect(
                    first.ClickCount == 1 && second.ClickCount == 2,
                    $"目标窗口将第二次按下识别为双击（ClickCount={first.ClickCount} → {second.ClickCount}）");
                Expect(
                    Near(first.ScreenPoint, expectedClickPoint, 2.0)
                    && Near(second.ScreenPoint, expectedClickPoint, 2.0),
                    $"双击模式的两次落点都在准星中心（目标 {expectedClickPoint.X:0.0},{expectedClickPoint.Y:0.0}；实际 {first.ScreenPoint.X:0.0},{first.ScreenPoint.Y:0.0} / {second.ScreenPoint.X:0.0},{second.ScreenPoint.Y:0.0}）");
                var interval = second.Timestamp - first.Timestamp;
                Expect(
                    interval > TimeSpan.FromMilliseconds(30) && interval < TimeSpan.FromMilliseconds(900),
                    $"两次点击间隔处于系统双击时间窗内（{interval.TotalMilliseconds:0} ms）");
            }

            Expect(_hintText.Text == "已在目标位置双击 1 次", "双击模式触发后给出完成提示");
            Expect(_timeText.Text == "00:00:00", "双击模式触发后读秒归零");
            await CaptureAsync("08-double-fired");

            await PauseAsync(700);
            Expect(_target.Hits.Count == 2, "双击触发后不会自动重复");

            RaiseClick(_resetButton);
            var resetIdle = await WaitForStatusAsync("待命", 900);
            Expect(resetIdle, "双击模式触发后可重置回待命");
            Expect(
                _clickModeButton.IsEnabled
                && AutomationName(_clickModeButton).Contains("当前为双击模式", StringComparison.Ordinal),
                "重置后切换按钮恢复可用并保持双击模式");
        }

        private async Task TestCloseConfirmationAsync()
        {
            Console.WriteLine();
            Console.WriteLine("-- 计时中的关闭保护 --");

            SetInputs("00", "00", "10");
            await PauseAsync(80);
            _target!.ResetLog();
            RaiseClick(_primaryButton);
            var running = await WaitForStatusAsync("计时中", 1000);
            Expect(running, "关闭保护测试中启动 10 秒倒计时");
            await PauseAsync(100);

            _widget!.Close();
            await PauseAsync(140);
            Expect(_widget.IsVisible, "计时中第一次关闭被拦截，窗口继续显示");
            Expect(
                _hintText.Text.Contains("再点一次", StringComparison.Ordinal)
                && _hintText.Text.Contains("关闭", StringComparison.Ordinal),
                "第一次关闭后出现“再点一次即可关闭”的确认提示");
            Expect(_target.Hits.Count == 0, "关闭确认阶段倒计时没有误触发");
            await CaptureAsync("07-close-confirm");

            RaiseClick(_resetButton);
            var cancelled = await WaitForStatusAsync("待命", 900);
            Expect(cancelled, "点击重置可退出关闭确认并回到待命");
            Expect(
                !_hintText.Text.Contains("再点一次", StringComparison.Ordinal),
                "重置后关闭确认提示消失");

            _target.ResetLog();
            RaiseClick(_primaryButton);
            await WaitForStatusAsync("计时中", 1000);
            await PauseAsync(100);

            var closed = false;
            _widget.Closed += (_, _) => closed = true;
            _widget.Close();
            await PauseAsync(100);
            Expect(_widget.IsVisible, "再次启动计时后，第一次关闭仍被拦截");
            _widget.Close();
            var didClose = await WaitUntilAsync(() => closed && !_widget.IsVisible, 1800);
            Expect(didClose, "确认后第二次关闭使组件退出");
            Expect(_target.Hits.Count == 0, "退出操作不会额外触发点击");

            using var savedDocument = JsonDocument.Parse(File.ReadAllText(_settingsFile));
            var savedRoot = savedDocument.RootElement;
            var savedLeft = savedRoot.GetProperty("windowLeftPx").GetInt32();
            var savedTop = savedRoot.GetProperty("windowTopPx").GetInt32();

            var restored = new MainWindow();
            try
            {
                restored.Show();
                await PauseAsync(180);
                var restoredRect = GetWindowRect(restored);
                Expect(
                    restoredRect.Left == savedLeft && restoredRect.Top == savedTop,
                    $"重新启动后恢复上次的物理像素位置（保存 {savedLeft},{savedTop}px；恢复 {restoredRect.Left},{restoredRect.Top}px）");
                var restoredModeButton = restored.FindName("ClickModeButton") as Button;
                Expect(
                    restoredModeButton is not null
                    && AutomationName(restoredModeButton).Contains("当前为双击模式", StringComparison.Ordinal),
                    "重新启动后保持并显示上次的双击模式");
            }
            finally
            {
                restored.Close();
                await PauseAsync(80);
            }
        }

        private void Expect(bool condition, string message)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine($"  PASS  {message}");
            }
            else
            {
                _failed++;
                Console.WriteLine($"  FAIL  {message}");
            }
        }

        private T Find<T>(string name) where T : class
        {
            return _widget?.FindName(name) as T
                ?? throw new InvalidOperationException($"找不到界面元素：{name}");
        }

        private void SetInputs(string hours, string minutes, string seconds)
        {
            _hoursBox.Text = hours;
            _minutesBox.Text = minutes;
            _secondsBox.Text = seconds;
        }

        private static void RaiseClick(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        }

        private static Color? BrushColor(Brush? brush)
        {
            return (brush as SolidColorBrush)?.Color;
        }

        private static string AutomationName(DependencyObject element)
        {
            return System.Windows.Automation.AutomationProperties.GetName(element) ?? string.Empty;
        }

        private string? ReadStringSetting(string propertyName)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(_settingsFile));
            return document.RootElement.TryGetProperty(propertyName, out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        private async Task<bool> WaitForStatusAsync(string expected, int timeoutMs)
        {
            return await WaitUntilAsync(() => _statusText.Text == expected, timeoutMs);
        }

        private static async Task<bool> WaitUntilAsync(Func<bool> predicate, int timeoutMs)
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.ElapsedMilliseconds < timeoutMs)
            {
                if (predicate())
                {
                    return true;
                }

                await Task.Delay(25);
            }

            return predicate();
        }

        private static async Task PauseAsync(int milliseconds)
        {
            await Task.Delay(milliseconds);
        }

        private void SetFireFailedForPreview(bool enabled)
        {
            var field = typeof(MainWindow).GetField(
                "_fireFailed",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("找不到预览状态字段");
            var update = typeof(MainWindow).GetMethod(
                "UpdateView",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("找不到界面刷新方法");
            field.SetValue(_widget, enabled);
            update.Invoke(_widget, null);
        }

        private Point GetReticlePoint()
        {
            return _reticleHost.PointToScreen(new Point(
                _reticleHost.ActualWidth / 2,
                _reticleHost.ActualHeight / 2));
        }

        private Point GetTargetPoint()
        {
            return _target!.TargetControl.PointToScreen(new Point(
                _target.TargetControl.ActualWidth / 2,
                _target.TargetControl.ActualHeight / 2));
        }

        private async Task<bool> PlaceWidgetOnTargetAsync()
        {
            if (_widget is null || _target is null)
            {
                return false;
            }

            _widget.UpdateLayout();
            _target.UpdateLayout();
            _widget.Topmost = true;
            _widget.Activate();
            await PauseAsync(60);

            var targetPoint = GetTargetPoint();
            var reticlePoint = GetReticlePoint();
            var deltaX = targetPoint.X - reticlePoint.X;
            var deltaY = targetPoint.Y - reticlePoint.Y;

            var handle = new WindowInteropHelper(_widget).Handle;
            if (!GetWindowRect(handle, out var windowRect))
            {
                return false;
            }

            SetWindowPos(
                handle,
                HwndTopmost,
                windowRect.Left + (int)Math.Round(deltaX),
                windowRect.Top + (int)Math.Round(deltaY),
                0,
                0,
                SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
            await PauseAsync(140);
            _widget.Activate();
            await PauseAsync(60);

            var aligned = GetReticlePoint();
            var targetNow = GetTargetPoint();
            return Near(aligned, targetNow, 1.5);
        }

        private async Task<bool> IsWidgetActuallyOnTopAsync()
        {
            if (_widget is null || _target is null)
            {
                return false;
            }

            var widgetHandle = new WindowInteropHelper(_widget).Handle;

            // The card owns the topmost z-order. The reticle hotspot itself is
            // explicitly made click-through for the instant the click is sent.
            var cardPoint = _widget.PointToScreen(new Point(250, 70));
            var cardHit = GetAncestor(
                WindowFromPoint(new NativePoint
                {
                    X = (int)Math.Round(cardPoint.X),
                    Y = (int)Math.Round(cardPoint.Y),
                }),
                GaRoot);
            await Task.CompletedTask;
            return cardHit == widgetHandle;
        }

        private async Task CaptureAsync(string name)
        {
            if (_widget is null || _target is null || !_widget.IsVisible)
            {
                return;
            }

            await Dispatcher.Yield(DispatcherPriority.Render);
            _target.UpdateLayout();
            _widget.UpdateLayout();

            const double renderDpi = 192.0;
            const double renderScale = renderDpi / 96.0;

            var targetBitmap = RenderVisual((FrameworkElement)_target.Content, renderDpi);
            var widgetBitmap = RenderVisual((FrameworkElement)_widget.Content, renderDpi);
            var widgetDpi = VisualTreeHelper.GetDpi(_widget);
            var targetOrigin = _target.PointToScreen(new Point(0, 0));
            var widgetOrigin = _widget.PointToScreen(new Point(0, 0));
            var offsetX = (widgetOrigin.X - targetOrigin.X) / widgetDpi.DpiScaleX;
            var offsetY = (widgetOrigin.Y - targetOrigin.Y) / widgetDpi.DpiScaleY;

            var composite = new DrawingVisual();
            using (var context = composite.RenderOpen())
            {
                context.DrawImage(
                    targetBitmap,
                    new Rect(0, 0, targetBitmap.PixelWidth / renderScale, targetBitmap.PixelHeight / renderScale));
                context.DrawImage(
                    widgetBitmap,
                    new Rect(
                        offsetX,
                        offsetY,
                        widgetBitmap.PixelWidth / renderScale,
                        widgetBitmap.PixelHeight / renderScale));
            }

            var output = new RenderTargetBitmap(
                targetBitmap.PixelWidth,
                targetBitmap.PixelHeight,
                renderDpi,
                renderDpi,
                PixelFormats.Pbgra32);
            output.Render(composite);
            output.Freeze();

            var path = Path.Combine(_previewsDirectory, name + ".png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(output));
            using var stream = File.Create(path);
            encoder.Save(stream);
        }

        private static RenderTargetBitmap RenderVisual(FrameworkElement element, double dpi)
        {
            var pixelWidth = (int)Math.Ceiling(element.ActualWidth * dpi / 96.0);
            var pixelHeight = (int)Math.Ceiling(element.ActualHeight * dpi / 96.0);
            if (pixelWidth <= 0 || pixelHeight <= 0)
            {
                throw new InvalidOperationException("不能渲染尺寸为零的视觉元素");
            }

            var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(element);
            bitmap.Freeze();
            return bitmap;
        }

        private async Task CleanUpAsync()
        {
            if (_widget is not null)
            {
                try
                {
                    if (_widget.IsVisible)
                    {
                        _widget.Close();
                        await PauseAsync(60);
                        if (_widget.IsVisible)
                        {
                            _widget.Close();
                        }
                    }
                }
                catch
                {
                    // Best-effort cleanup; do not mask a test failure.
                }
            }

            try
            {
                _target?.Close();
            }
            catch
            {
                // Best-effort cleanup.
            }

            if (_hasOriginalCursor)
            {
                SetCursorPos(_originalCursor.X, _originalCursor.Y);
            }

            try
            {
                Environment.SetEnvironmentVariable("TIMEDMOUSE_SETTINGS_DIR", null);
                if (Directory.Exists(_settingsDirectory))
                {
                    Directory.Delete(_settingsDirectory, recursive: true);
                }
            }
            catch
            {
                // Temporary test data is harmless if the OS still has it open.
            }
        }

        private static bool Near(Point a, Point b, double tolerance)
        {
            return Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance;
        }

        private static bool DragWithSystemMouse(int startX, int startY, int deltaX, int deltaY)
        {
            if (!SetCursorPos(startX, startY))
            {
                return false;
            }

            // Give a hover tooltip time to close and the target window time
            // to finish processing activation before pressing the button.
            Thread.Sleep(300);
            if (!SendMouseButton(MouseEventLeftDown))
            {
                return false;
            }

            // Let WPF enter its modal DragMove loop before the first move.
            Thread.Sleep(260);
            const int steps = 8;
            for (var step = 1; step <= steps; step++)
            {
                var x = startX + deltaX * step / steps;
                var y = startY + deltaY * step / steps;
                SetCursorPos(x, y);
                Thread.Sleep(32);
            }

            Thread.Sleep(90);
            var released = SendMouseButton(MouseEventLeftUp);
            Thread.Sleep(120);
            return released;
        }

        private static bool SendMouseButton(uint flag)
        {
            var inputs = new[]
            {
                new NativeInputStruct
                {
                    Type = InputMouse,
                    Data = new InputUnion
                    {
                        Mouse = new MouseInputStruct
                        {
                            Flags = flag,
                        },
                    },
                },
            };
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInputStruct>()) == inputs.Length;
        }
    }

    private static NativeRect GetWindowRect(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out var rect))
        {
            throw new InvalidOperationException("GetWindowRect failed");
        }

        return rect;
    }

    private static NativeRect GetPrimaryWorkArea()
    {
        if (!SystemParametersInfo(SpiGetWorkArea, 0, out var rect, 0))
        {
            throw new InvalidOperationException("SystemParametersInfo(SPI_GETWORKAREA) failed");
        }

        return rect;
    }

    private static void CenterWindowInWorkArea(Window window, NativeRect workArea, nint insertAfter)
    {
        var rect = GetWindowRect(window);
        var left = workArea.Left + (workArea.Width - rect.Width) / 2;
        var top = workArea.Top + (workArea.Height - rect.Height) / 2;
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowPos(
            handle,
            insertAfter,
            left,
            top,
            0,
            0,
            SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;

        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInputStruct
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInputStruct Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInputStruct
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    private const uint GaRoot = 2;
    private const uint SpiGetWorkArea = 0x0030;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint windowHandle, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint windowHandle,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(
        uint numberOfInputs,
        NativeInputStruct[] inputs,
        int sizeOfInput);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint windowHandle, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(
        uint action,
        uint parameter,
        out NativeRect rect,
        uint winIni);
}
