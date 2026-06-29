// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aurena.UI.Common;

// A determinate circular progress ring. Draws a faint full-circle track and a
// foreground arc sweeping clockwise from twelve o'clock for Progress (0–1).
// Drawn directly (no child controls) so it stays cheap inside virtualized rows.
public class ProgressRing : Control
{
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<ProgressRing, double>(nameof(Progress));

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

    static ProgressRing()
    {
        AffectsRender<ProgressRing>(ProgressProperty, ThicknessProperty, ForegroundProperty, TrackBrushProperty);
        AffectsMeasure<ProgressRing>(DiameterProperty);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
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

        var progress = Math.Clamp(Progress, 0, 1);
        if (progress <= 0 || Foreground is not { } foreground)
        {
            return;
        }

        var pen = new Pen(foreground, Thickness)
        {
            LineCap = PenLineCap.Round
        };
        if (progress >= 1)
        {
            context.DrawEllipse(null, pen, center, radius, radius);
            return;
        }

        const double start = -Math.PI / 2;
        var sweep = 2 * Math.PI * progress;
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