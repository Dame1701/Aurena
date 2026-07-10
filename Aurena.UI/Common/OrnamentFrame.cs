// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Aurena.UI.Common;

/// <summary>
///     A panel frame whose border is drawn from a single top-left corner geometry, mirrored to the other
///     three corners, with straight edges between them. The default corner is a quarter-round arc, so with no
///     geometry supplied it renders the same rounded-rectangle border as the app's standard <c>.surface</c>
///     (background + hairline border + rounded corners). A skin can replace <see cref="CornerGeometry" /> to
///     restyle every frame by designing just one quarter — the control handles the mirroring and the flexing
///     straight edges between corners. A "double line" is simply two parallel figures in the corner geometry.
/// </summary>
public class OrnamentFrame : Decorator
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<OrnamentFrame, IBrush?>(nameof(Background));

    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        AvaloniaProperty.Register<OrnamentFrame, IBrush?>(nameof(BorderBrush));

    public static readonly StyledProperty<double> BorderThicknessProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(BorderThickness), 1.0);

    public static readonly StyledProperty<double> CornerRadiusProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(CornerRadius), 5.0);

    // The square box the corner geometry occupies. Defaults (NaN) to the corner radius so the built-in arc
    // matches CornerRadius; a skin's ornate corner sets a larger box and its own geometry.
    public static readonly StyledProperty<double> CornerSizeProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(CornerSize), double.NaN);

    // The top-left corner outline, authored from (CornerSize,0) on the top edge to (0,CornerSize) on the left
    // edge so the mirrored copies and the straight edges join up. Null = the built-in quarter-round arc.
    public static readonly StyledProperty<Geometry?> CornerGeometryProperty =
        AvaloniaProperty.Register<OrnamentFrame, Geometry?>(nameof(CornerGeometry));

    static OrnamentFrame()
    {
        AffectsRender<OrnamentFrame>(BackgroundProperty, BorderBrushProperty, BorderThicknessProperty,
            CornerRadiusProperty, CornerSizeProperty, CornerGeometryProperty);
        AffectsMeasure<OrnamentFrame>(BorderThicknessProperty, PaddingProperty);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public IBrush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public double BorderThickness
    {
        get => GetValue(BorderThicknessProperty);
        set => SetValue(BorderThicknessProperty, value);
    }

    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public double CornerSize
    {
        get => GetValue(CornerSizeProperty);
        set => SetValue(CornerSizeProperty, value);
    }

    public Geometry? CornerGeometry
    {
        get => GetValue(CornerGeometryProperty);
        set => SetValue(CornerGeometryProperty, value);
    }

    private double EffectiveCornerSize => double.IsNaN(CornerSize) ? CornerRadius : CornerSize;

    // Inset the child by the border as well as Padding, so content never sits under the stroke (matches how a
    // Border reserves its BorderThickness). We take over layout from Decorator to add that border inset.
    private Thickness ContentInset()
    {
        var p = Padding;
        var b = BorderThickness;
        return new Thickness(p.Left + b, p.Top + b, p.Right + b, p.Bottom + b);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var inset = ContentInset();
        var child = Child;
        if (child is null)
        {
            return new Size(inset.Left + inset.Right, inset.Top + inset.Bottom);
        }

        child.Measure(availableSize.Deflate(inset));
        return child.DesiredSize.Inflate(inset);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(finalSize).Deflate(ContentInset()));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var radius = CornerRadius;
        if (Background is { } background)
        {
            context.DrawRectangle(background, null, new RoundedRect(new Rect(0, 0, w, h), radius));
        }

        if (BorderBrush is not { } stroke || BorderThickness <= 0)
        {
            return;
        }

        var pen = new Pen(stroke, BorderThickness) { LineJoin = PenLineJoin.Round, LineCap = PenLineCap.Round };
        var cs = EffectiveCornerSize;
        var half = BorderThickness / 2.0; // sit the stroke inside the bounds, like a Border
        var geo = CornerGeometry ?? BuildDefaultArc(cs);

        // The one authored top-left corner, stamped at each corner with a mirror flip. Its local (CornerSize,0)
        // and (0,CornerSize) endpoints land exactly where the straight edges begin, on every side.
        DrawCorner(context, geo, pen, Matrix.CreateTranslation(half, half));
        DrawCorner(context, geo, pen, Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(w - half, half));
        DrawCorner(context, geo, pen, Matrix.CreateScale(-1, -1) * Matrix.CreateTranslation(w - half, h - half));
        DrawCorner(context, geo, pen, Matrix.CreateScale(1, -1) * Matrix.CreateTranslation(half, h - half));

        // Straight edges between the corner boxes.
        context.DrawLine(pen, new Point(half + cs, half), new Point(w - half - cs, half));
        context.DrawLine(pen, new Point(w - half, half + cs), new Point(w - half, h - half - cs));
        context.DrawLine(pen, new Point(w - half - cs, h - half), new Point(half + cs, h - half));
        context.DrawLine(pen, new Point(half, h - half - cs), new Point(half, half + cs));
    }

    private static void DrawCorner(DrawingContext context, Geometry geometry, Pen pen, Matrix transform)
    {
        using (context.PushTransform(transform))
        {
            context.DrawGeometry(null, pen, geometry);
        }
    }

    // Quarter-round: from the top edge (cs,0) arcing to the left edge (0,cs), matching a CornerRadius rounding.
    private static Geometry BuildDefaultArc(double cornerSize)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(cornerSize, 0), false);
            ctx.ArcTo(new Point(0, cornerSize), new Size(cornerSize, cornerSize), 0, false, SweepDirection.CounterClockwise);
            ctx.EndFigure(false);
        }

        return geometry;
    }
}
