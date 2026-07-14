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
///     geometry supplied it renders the same rounded-rectangle border as a plain surface (background + hairline
///     border + rounded corners). A skin can replace <see cref="CornerGeometry" /> to restyle every frame by
///     designing just one quarter; a centre <see cref="EdgeGeometry" /> motif and a <see cref="BorderGap" />
///     double line build on that. The frame is composed as three layers — a rounded background beneath, the
///     content, and a hit-transparent stroke overlay on top — so the ornament paints <em>over</em> the content
///     edges and reserves no layout padding (Panel seals Render, hence the background is its own bottom layer).
/// </summary>
public class OrnamentFrame : Panel
{
    // The frame's own background brush. NB: not the inherited Panel.Background — Panel's sealed Render would
    // fill that as a square, squaring off our rounded corners — so Panel.Background is left null and the
    // rounded fill is painted by the bottom layer from this property instead.
    public static readonly StyledProperty<IBrush?> FrameBackgroundProperty =
        AvaloniaProperty.Register<OrnamentFrame, IBrush?>(nameof(FrameBackground));

    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        AvaloniaProperty.Register<OrnamentFrame, IBrush?>(nameof(BorderBrush));

    public static readonly StyledProperty<double> BorderThicknessProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(BorderThickness), 1.0);

    public static readonly StyledProperty<double> CornerRadiusProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(CornerRadius), 5.0);

    // Content inset. Defaults to 0 — the ornament overlays the content edges rather than reserving space; a
    // skin can still push the content in if a particular border wants breathing room.
    public static readonly StyledProperty<Thickness> PaddingProperty =
        AvaloniaProperty.Register<OrnamentFrame, Thickness>(nameof(Padding));

    // The square box the corner geometry occupies. Defaults (NaN) to the corner radius so the built-in arc
    // matches CornerRadius; a skin's ornate corner sets a larger box and its own geometry.
    public static readonly StyledProperty<double> CornerSizeProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(CornerSize), double.NaN);

    // The top-left corner outline, authored from (CornerSize,0) on the top edge to (0,CornerSize) on the left
    // edge so the mirrored copies and the straight edges join up. Null = the built-in quarter-round arc.
    public static readonly StyledProperty<Geometry?> CornerGeometryProperty =
        AvaloniaProperty.Register<OrnamentFrame, Geometry?>(nameof(CornerGeometry));

    // An optional accent (e.g. a screw / rivet / stud) authored in the top-left corner box and mirrored to
    // all four corners. Drawn once per corner regardless of BorderGap, so a double border keeps one accent.
    public static readonly StyledProperty<Geometry?> CornerAccentGeometryProperty =
        AvaloniaProperty.Register<OrnamentFrame, Geometry?>(nameof(CornerAccentGeometry));

    // An optional motif centred on each edge, authored along the top edge from (-EdgeSize/2,0) to
    // (EdgeSize/2,0) and bulging into the frame (+y). It is stamped rotated onto all four edges (always
    // pointing inward), with the straight edge flexing to either side. Null = plain straight edges.
    public static readonly StyledProperty<Geometry?> EdgeGeometryProperty =
        AvaloniaProperty.Register<OrnamentFrame, Geometry?>(nameof(EdgeGeometry));

    // The extent the edge motif occupies along an edge (the gap the straight edge leaves for it).
    public static readonly StyledProperty<double> EdgeSizeProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(EdgeSize));

    // When > 0, the whole ornament (corners + edges) is drawn a second time offset inward by this many
    // device pixels, giving a concentric double border. 0 = a single line.
    public static readonly StyledProperty<double> BorderGapProperty =
        AvaloniaProperty.Register<OrnamentFrame, double>(nameof(BorderGap));

    // Changing any of these repaints the stroke overlay (they don't affect the background or layout).
    private static readonly HashSet<AvaloniaProperty> StrokeAffectingProperties =
    [
        BorderBrushProperty, BorderThicknessProperty, CornerSizeProperty, CornerGeometryProperty,
        CornerAccentGeometryProperty, EdgeGeometryProperty, EdgeSizeProperty, BorderGapProperty
    ];

    // The rounded background (bottom) and the stroke ornament (top), each a hit-transparent child so the
    // content sits between them and the border overlays it (see class summary).
    private readonly RenderLayer _background;
    private readonly RenderLayer _overlay;

    static OrnamentFrame()
    {
        AffectsMeasure<OrnamentFrame>(PaddingProperty);
        AffectsArrange<OrnamentFrame>(CornerRadiusProperty, BorderThicknessProperty, BorderGapProperty);
    }

    public OrnamentFrame()
    {
        _background = new RenderLayer(RenderBackground)
        {
            IsHitTestVisible = false
        };
        _overlay = new RenderLayer(RenderBorder)
        {
            IsHitTestVisible = false
        };
    }

    public IBrush? FrameBackground
    {
        get => GetValue(FrameBackgroundProperty);
        set => SetValue(FrameBackgroundProperty, value);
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

    public Thickness Padding
    {
        get => GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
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

    public Geometry? CornerAccentGeometry
    {
        get => GetValue(CornerAccentGeometryProperty);
        set => SetValue(CornerAccentGeometryProperty, value);
    }

    public Geometry? EdgeGeometry
    {
        get => GetValue(EdgeGeometryProperty);
        set => SetValue(EdgeGeometryProperty, value);
    }

    public double EdgeSize
    {
        get => GetValue(EdgeSizeProperty);
        set => SetValue(EdgeSizeProperty, value);
    }

    public double BorderGap
    {
        get => GetValue(BorderGapProperty);
        set => SetValue(BorderGapProperty, value);
    }

    private double EffectiveCornerSize => double.IsNaN(CornerSize) ? CornerRadius : CornerSize;

    // The single content child — everything in Children except our own background / stroke layers.
    private Control? Content =>
        Children.FirstOrDefault(c => !ReferenceEquals(c, _background) && !ReferenceEquals(c, _overlay));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == FrameBackgroundProperty || change.Property == CornerRadiusProperty)
        {
            _background.InvalidateVisual();
        }

        // The strokes live on the overlay, so an ornament change must invalidate it, not just this control.
        if (change.Property == CornerRadiusProperty || StrokeAffectingProperties.Contains(change.Property))
        {
            _overlay.InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureLayers();
        _background.Measure(availableSize);
        _overlay.Measure(availableSize);

        var inset = Padding;
        var content = Content;
        if (content is null)
        {
            return new Size(inset.Left + inset.Right, inset.Top + inset.Bottom);
        }

        content.Measure(availableSize.Deflate(inset));
        return content.DesiredSize.Inflate(inset);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var full = new Rect(finalSize);
        _background.Arrange(full);

        var contentRect = full.Deflate(Padding);
        if (Content is { } content)
        {
            content.Arrange(contentRect);
            content.Clip = BuildContentClip(contentRect.Size);
        }

        _overlay.Arrange(full);
        _background.InvalidateVisual();
        _overlay.InvalidateVisual();
        return finalSize;
    }

    // Keep the background bottom-most and the stroke overlay top-most; the content sits between them.
    private void EnsureLayers()
    {
        if (!Children.Contains(_background))
        {
            Children.Insert(0, _background);
        }
        else if (Children.IndexOf(_background) != 0)
        {
            Children.Remove(_background);
            Children.Insert(0, _background);
        }

        if (!Children.Contains(_overlay))
        {
            Children.Add(_overlay);
        }
        else if (!ReferenceEquals(Children[^1], _overlay))
        {
            Children.Remove(_overlay);
            Children.Add(_overlay);
        }
    }

    // The rounded background, painted beneath the content by the bottom layer.
    private void RenderBackground(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w > 0 && h > 0 && FrameBackground is { } background)
        {
            context.DrawRectangle(background, null, new RoundedRect(new Rect(0, 0, w, h), CornerRadius));
        }
    }

    // The ornament strokes, painted over the content by the top layer.
    private void RenderBorder(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0 || BorderBrush is not { } stroke || BorderThickness <= 0)
        {
            return;
        }

        var pen = new Pen(stroke, BorderThickness)
        {
            LineJoin = PenLineJoin.Round,
            LineCap = PenLineCap.Round
        };
        var cs = EffectiveCornerSize;
        var half = BorderThickness / 2.0; // sit the stroke inside the bounds, like a Border
        var geo = CornerGeometry ?? BuildDefaultArc(cs);
        var motif = EdgeGeometry;
        var es = EdgeSize;

        DrawBorderLayer(context, pen, half, w, h, cs, geo, motif, es);

        // Optional concentric inner border — the corners repeated inset inward for a "double line", but with
        // plain (motif-free) edges so the edge ornament stays a single feature on the outer line only.
        var gap = BorderGap;
        if (gap > 0)
        {
            DrawBorderLayer(context, pen, half + gap, w, h, cs, geo, null, es);
        }

        // Optional corner accent (a screw / rivet), stamped once at each corner regardless of the double border.
        if (CornerAccentGeometry is { } accent)
        {
            DrawCorner(context, accent, pen, Matrix.CreateTranslation(half, half));
            DrawCorner(context, accent, pen, Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(w - half, half));
            DrawCorner(context, accent, pen, Matrix.CreateScale(-1, -1) * Matrix.CreateTranslation(w - half, h - half));
            DrawCorner(context, accent, pen, Matrix.CreateScale(1, -1) * Matrix.CreateTranslation(half, h - half));
        }
    }

    // One concentric ring of the ornament: the mirrored corner at each corner + the flexing edges between,
    // all sitting `inset` device pixels in from the bounds. Called twice for a double border.
    private static void DrawBorderLayer(DrawingContext context, Pen pen, double inset, double w, double h,
        double cs, Geometry geo, Geometry? motif, double es)
    {
        // The one authored top-left corner, stamped at each corner with a mirror flip. Its local (CornerSize,0)
        // and (0,CornerSize) endpoints land exactly where the straight edges begin, on every side.
        DrawCorner(context, geo, pen, Matrix.CreateTranslation(inset, inset));
        DrawCorner(context, geo, pen, Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(w - inset, inset));
        DrawCorner(context, geo, pen, Matrix.CreateScale(-1, -1) * Matrix.CreateTranslation(w - inset, h - inset));
        DrawCorner(context, geo, pen, Matrix.CreateScale(1, -1) * Matrix.CreateTranslation(inset, h - inset));

        // Edges between the corner boxes. Each flexes around the optional centre motif (stamped rotated so it
        // always points into the frame); with no motif each is one straight line.
        DrawEdge(context, pen, new Point(inset + cs, inset), new Point(w - inset - cs, inset), motif, es,
            Matrix.CreateTranslation(w / 2.0, inset));
        DrawEdge(context, pen, new Point(w - inset, inset + cs), new Point(w - inset, h - inset - cs), motif, es,
            Matrix.CreateRotation(Math.PI / 2.0) * Matrix.CreateTranslation(w - inset, h / 2.0));
        DrawEdge(context, pen, new Point(w - inset - cs, h - inset), new Point(inset + cs, h - inset), motif, es,
            Matrix.CreateRotation(Math.PI) * Matrix.CreateTranslation(w / 2.0, h - inset));
        DrawEdge(context, pen, new Point(inset, h - inset - cs), new Point(inset, inset + cs), motif, es,
            Matrix.CreateRotation(3.0 * Math.PI / 2.0) * Matrix.CreateTranslation(inset, h / 2.0));
    }

    private static void DrawCorner(DrawingContext context, Geometry geometry, Pen pen, Matrix transform)
    {
        using (context.PushTransform(transform))
        {
            context.DrawGeometry(null, pen, geometry);
        }
    }

    // Draws one edge from start to end. With a centre motif it leaves an EdgeSize-wide gap at the midpoint,
    // draws the straight runs either side, and stamps the motif via the supplied placement transform (which
    // centres + rotates it so it points into the frame). Falls back to one straight line when there is no
    // motif or the edge is too short to host it.
    private static void DrawEdge(DrawingContext context, Pen pen, Point start, Point end, Geometry? motif,
        double edgeSize, Matrix motifPlacement)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (motif is null || edgeSize <= 0 || length <= edgeSize)
        {
            context.DrawLine(pen, start, end);
            return;
        }

        var reach = edgeSize / 2.0;
        var ux = dx / length;
        var uy = dy / length;
        var centre = new Point((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
        var innerStart = new Point(centre.X - ux * reach, centre.Y - uy * reach);
        var innerEnd = new Point(centre.X + ux * reach, centre.Y + uy * reach);

        context.DrawLine(pen, start, innerStart);
        context.DrawLine(pen, innerEnd, end);
        using (context.PushTransform(motifPlacement))
        {
            context.DrawGeometry(null, pen, motif);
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

    // Clips the content to just inside the innermost border line, so a child's solid fills (header/footer bars,
    // the editor-name strip) are cut at the inner frame rather than bleeding into the border channel. The
    // transparent content areas are unaffected. When Padding already puts the content inside the inner line the
    // per-side inset is 0, so this is a no-op beyond rounding the corners.
    private Geometry BuildContentClip(Size content)
    {
        var innerEdge = BorderThickness + Math.Max(0, BorderGap);
        var left = Math.Max(0, innerEdge - Padding.Left);
        var top = Math.Max(0, innerEdge - Padding.Top);
        var right = Math.Max(0, innerEdge - Padding.Right);
        var bottom = Math.Max(0, innerEdge - Padding.Bottom);
        var w = Math.Max(0, content.Width - left - right);
        var h = Math.Max(0, content.Height - top - bottom);
        return BuildRoundedRectGeometry(left, top, w, h, CornerRadius);
    }

    // A closed rounded rectangle at the given origin, used to clip the content.
    private static Geometry BuildRoundedRectGeometry(double x, double y, double w, double h, double radius)
    {
        var r = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2.0));
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x + r, y));
            ctx.LineTo(new Point(x + w - r, y));
            ctx.ArcTo(new Point(x + w, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(x + w, y + h - r));
            ctx.ArcTo(new Point(x + w - r, y + h), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(x + r, y + h));
            ctx.ArcTo(new Point(x, y + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(x, y + r));
            ctx.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(true);
        }

        return geometry;
    }

    // A hit-transparent visual whose Render is delegated to the frame, letting the frame paint a layer either
    // beneath the content (background) or above it (strokes) — Avalonia renders a control behind its children.
    private sealed class RenderLayer : Control
    {
        private readonly Action<DrawingContext> _render;

        public RenderLayer(Action<DrawingContext> render)
        {
            _render = render;
        }

        public override void Render(DrawingContext context) => _render(context);
    }
}