using System.Windows;
using System.Windows.Media;

namespace TimedMouse.Controls;

public enum ReticleState
{
    Idle,
    Running,
    Paused,
    Fired,
    Error,
}

/// <summary>
/// A vector reticle with a clear center hole. The ring doubles as the countdown
/// progress indicator, while the four outer ticks and center dot mark the exact
/// screen point that will be clicked.
/// </summary>
public sealed class TargetReticle : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress),
        typeof(double),
        typeof(TargetReticle),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State),
        typeof(ReticleState),
        typeof(TargetReticle),
        new FrameworkPropertyMetadata(ReticleState.Idle, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public ReticleState State
    {
        get => (ReticleState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var center = new Point(width / 2, height / 2);
        var radius = Math.Min(width, height) * 0.39;
        var accent = GetAccent(State);
        var progress = Math.Clamp(Progress, 0, 1);

        // Dark underlay keeps the dial legible over bright windows.
        drawingContext.DrawEllipse(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), 8.0),
            center,
            radius,
            radius);

        drawingContext.DrawEllipse(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)), 3.2),
            center,
            radius,
            radius);

        if (progress <= 0.0005)
        {
            DrawCenterMark(drawingContext, center, accent, State);
            return;
        }

        var glow = new Pen(new SolidColorBrush(Color.FromArgb(44, accent.R, accent.G, accent.B)), 9.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        var ring = new Pen(new SolidColorBrush(accent), 3.6)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };

        if (progress >= 0.9995)
        {
            drawingContext.DrawEllipse(null, glow, center, radius, radius);
            drawingContext.DrawEllipse(null, ring, center, radius, radius);
        }
        else
        {
            var geometry = BuildArc(center, radius, progress);
            drawingContext.DrawGeometry(null, glow, geometry);
            drawingContext.DrawGeometry(null, ring, geometry);

            if (State == ReticleState.Running)
            {
                var angle = -Math.PI / 2 + 2 * Math.PI * progress;
                var tip = new Point(
                    center.X + radius * Math.Cos(angle),
                    center.Y + radius * Math.Sin(angle));
                drawingContext.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(95, accent.R, accent.G, accent.B)),
                    null,
                    tip,
                    4.2,
                    4.2);
                drawingContext.DrawEllipse(Brushes.White, null, tip, 1.55, 1.55);
            }
        }

        // Four cardinal ticks point at the click position without covering it.
        var tickBrush = new SolidColorBrush(Color.FromArgb(190, accent.R, accent.G, accent.B));
        var tickPen = new Pen(tickBrush, 2.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        var innerRadius = radius - 12.0;
        var outerRadius = radius - 5.5;
        for (var i = 0; i < 4; i++)
        {
            var angle = Math.PI / 2 * i;
            var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            drawingContext.DrawLine(
                tickPen,
                center + direction * innerRadius,
                center + direction * outerRadius);
        }

        DrawCenterMark(drawingContext, center, accent, State);
    }

    private static void DrawCenterMark(
        DrawingContext drawingContext,
        Point center,
        Color accent,
        ReticleState state)
    {
        if (state is ReticleState.Fired or ReticleState.Error)
        {
            var glyphPen = new Pen(new SolidColorBrush(Color.FromArgb(235, accent.R, accent.G, accent.B)), 2.7)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };
            var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(42, accent.R, accent.G, accent.B)), 6.0)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round,
            };

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                if (state == ReticleState.Fired)
                {
                    context.BeginFigure(center + new Vector(-7.5, 0.5), isFilled: false, isClosed: false);
                    context.LineTo(center + new Vector(-1.8, 6.2), isStroked: true, isSmoothJoin: true);
                    context.LineTo(center + new Vector(8.2, -6.0), isStroked: true, isSmoothJoin: true);
                }
                else
                {
                    context.BeginFigure(center + new Vector(-5.5, -5.5), isFilled: false, isClosed: false);
                    context.LineTo(center + new Vector(5.5, 5.5), isStroked: true, isSmoothJoin: true);
                    context.BeginFigure(center + new Vector(5.5, -5.5), isFilled: false, isClosed: false);
                    context.LineTo(center + new Vector(-5.5, 5.5), isStroked: true, isSmoothJoin: true);
                }
            }

            geometry.Freeze();
            drawingContext.DrawGeometry(null, glowPen, geometry);
            drawingContext.DrawGeometry(null, glyphPen, geometry);
            return;
        }

        drawingContext.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(44, accent.R, accent.G, accent.B)),
            null,
            center,
            5.4,
            5.4);
        drawingContext.DrawEllipse(new SolidColorBrush(accent), null, center, 2.15, 2.15);
    }

    private static StreamGeometry BuildArc(Point center, double radius, double progress)
    {
        var start = new Point(center.X, center.Y - radius);
        var angle = -Math.PI / 2 + 2 * Math.PI * progress;
        var end = new Point(
            center.X + radius * Math.Cos(angle),
            center.Y + radius * Math.Sin(angle));

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, isFilled: false, isClosed: false);
            context.ArcTo(
                end,
                new Size(radius, radius),
                0,
                progress > 0.5,
                SweepDirection.Clockwise,
                isStroked: true,
                isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Color GetAccent(ReticleState state)
    {
        return state switch
        {
            ReticleState.Running => Color.FromRgb(0xFF, 0xB3, 0x6B),
            ReticleState.Paused => Color.FromRgb(0xEA, 0xC2, 0x6F),
            ReticleState.Fired => Color.FromRgb(0x77, 0xDF, 0xB4),
            ReticleState.Error => Color.FromRgb(0xFF, 0x7D, 0x7D),
            _ => Color.FromRgb(0xFF, 0xC0, 0x85),
        };
    }
}
