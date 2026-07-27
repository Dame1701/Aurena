// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Aurena.UI.Common;

// A circular progress ring. Draws a faint full-circle track and a foreground arc: either sweeping clockwise
// from twelve o'clock for Progress (0–1), or — when IsIndeterminate — a fixed-length arc rotating steadily
// for work of unknown length (an export resolving its rows). Drawn directly (no child controls) so it stays
// cheap inside virtualized rows.
public class ProgressRing : Control
{
    // A quarter-circle arc reads clearly as "spinning" without looking like a nearly-finished determinate ring.
    private const double IndeterminateSweep = 2 * Math.PI * 0.25;

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ProgressRing, double>(nameof(Progress));

    public static readonly StyledProperty<bool> IsIndeterminateProperty =
        AvaloniaProperty.Register<ProgressRing, bool>(nameof(IsIndeterminate));

    public static readonly StyledProperty<double> ThicknessProperty =
        AvaloniaProperty.Register<ProgressRing, double>(nameof(Thickness), 2.5);

    public static readonly StyledProperty<double> DiameterProperty =
        AvaloniaProperty.Register<ProgressRing, double>(nameof(Diameter), 18);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<ProgressRing, IBrush?>(
            nameof(Foreground), new SolidColorBrush(Color.FromRgb(0x4C, 0x9A, 0xFF)));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<ProgressRing, IBrush?>(
            nameof(TrackBrush), new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)));

    // Advances the indeterminate arc's rotation; ~60 fps, running only while spinning and on-screen.
    private readonly DispatcherTimer _spinTimer;
    private double _spinAngle = -Math.PI / 2;
    private bool _isAttached;

    static ProgressRing()
    {
        AffectsRender<ProgressRing>(
            ProgressProperty, ThicknessProperty, ForegroundProperty, TrackBrushProperty, IsIndeterminateProperty);
        AffectsMeasure<ProgressRing>(DiameterProperty);
    }

    public ProgressRing()
    {
        _spinTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            _spinAngle += 0.12;
            InvalidateVisual();
        });
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    // Spin a fixed arc for work of unknown length, rather than sweeping Progress. The timer only runs while
    // this is true and the ring is attached, so an off-screen or determinate ring costs nothing.
    public bool IsIndeterminate
    {
        get => GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    public double Thickness
    {
        get => GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public double Diameter
    {
        get => GetValue(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
        => new(Diameter, Diameter);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        UpdateSpinTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        _spinTimer.Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsIndeterminateProperty)
        {
            UpdateSpinTimer();
        }
    }

    private void UpdateSpinTimer()
    {
        if (IsIndeterminate && _isAttached)
        {
            _spinTimer.Start();
        }
        else
        {
            _spinTimer.Stop();
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        var radius = (size - Thickness) / 2;
        if (radius <= 0)
        {
            return;
        }

        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);

        if (TrackBrush is { } track)
        {
            context.DrawEllipse(null, new Pen(track, Thickness), center, radius, radius);
        }

        if (Foreground is not { } foreground)
        {
            return;
        }

        var pen = new Pen(foreground, Thickness)
        {
            LineCap = PenLineCap.Round
        };

        // Indeterminate: a fixed arc starting at the ever-advancing spin angle, regardless of Progress.
        if (IsIndeterminate)
        {
            DrawArc(context, pen, center, radius, _spinAngle, IndeterminateSweep);
            return;
        }

        var progress = Math.Clamp(Progress, 0, 1);
        if (progress <= 0)
        {
            return;
        }

        if (progress >= 1)
        {
            context.DrawEllipse(null, pen, center, radius, radius);
            return;
        }

        DrawArc(context, pen, center, radius, -Math.PI / 2, 2 * Math.PI * progress);
    }

    private static void DrawArc(DrawingContext context, Pen pen, Point center, double radius, double start, double sweep)
    {
        var end = start + sweep;
        var startPoint = center + new Vector(Math.Cos(start) * radius, Math.Sin(start) * radius);
        var endPoint = center + new Vector(Math.Cos(end) * radius, Math.Sin(end) * radius);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(startPoint, false);
            ctx.ArcTo(endPoint, new Size(radius, radius), 0, sweep > Math.PI, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geometry);
    }
}