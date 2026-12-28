using System.Windows;
using System.Windows.Input;

namespace TimedMouse.UiTests;

public sealed record ClickRecord(
    DateTimeOffset Timestamp,
    Point ScreenPoint,
    MouseButton Button,
    int ClickCount);

public partial class TargetWindow : Window
{
    private readonly List<ClickRecord> _hits = new();

    public TargetWindow()
    {
        InitializeComponent();
    }

    public IReadOnlyList<ClickRecord> Hits => _hits;

    public void ResetLog()
    {
        _hits.Clear();
        ClickCountText.Text = "已收到点击：0 次";
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var screenPoint = PointToScreen(e.GetPosition(this));
        _hits.Add(new ClickRecord(
            DateTimeOffset.Now,
            screenPoint,
            e.ChangedButton,
            e.ClickCount));
        ClickCountText.Text = $"已收到点击：{_hits.Count} 次";
    }
}
