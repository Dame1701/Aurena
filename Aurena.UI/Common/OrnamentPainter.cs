// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Aurena.UI.Common;

/// <summary>
///     Draws an <see cref="OrnamentStyle" /> for <see cref="OrnamentFrame" />: the border image's edges and
///     corners, then fills, then strokes. With no style it draws the plain rounded-rectangle hairline. The
///     frame owns layers and layout; this owns what goes on them.
/// </summary>
internal static class OrnamentPainter
{
    private const double Quarter = Math.PI / 2.0;

    /// <summary>Draws the ornament overlay: image edges/corners, fills, strokes.</summary>
    public static void PaintOverlay(
        DrawingContext context, Size size, OrnamentStyle? style, bool dark, IBrush? defaultStroke,
        double defaultThickness, double cornerRadius)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        PaintImage(context, size, style?.Image, dark, centre: false);

        var thickness = style?.Thickness ?? defaultThickness;
        var plan = BuildPlan(size, style, thickness, style?.CornerSize ?? cornerRadius);
        var stroke = new PaintSource(style?.Stroke, dark, size, null, defaultStroke);
        var fill = new PaintSource(style?.Fill, dark, size, stroke, null);

        foreach (var (geometry, placement) in plan.Fills)
        {
            if (fill.For(placement, geometry) is { } brush)
            {
                using (context.PushTransform(placement))
                {
                    context.DrawGeometry(brush, null, geometry);
                }
            }
        }

        if (thickness <= 0)
        {
            return;
        }

        foreach (var (geometry, placement) in plan.Strokes)
        {
            if (stroke.For(placement, geometry) is { } brush)
            {
                using (context.PushTransform(placement))
                {
                    context.DrawGeometry(null, MakePen(brush, thickness), geometry);
                }
            }
        }

        // The straight runs between the corners; a skin whose border image draws its own edges turns them off.
        if (style?.Outline != false && stroke.For(Matrix.Identity) is { } lineBrush)
        {
            var pen = MakePen(lineBrush, thickness);
            foreach (var (from, to) in plan.Lines)
            {
                context.DrawLine(pen, from, to);
            }
        }
    }

    /// <summary>Draws the centre of the border image, which sits under the content.</summary>
    public static void PaintCentre(DrawingContext context, Size size, OrnamentStyle? style, bool dark) =>
        PaintImage(context, size, style?.Image, dark, centre: true);

    /// <summary>The glow for the overlay, or null when the style has none or no colour to glow in.</summary>
    public static DropShadowEffect? BuildGlow(OrnamentStyle? style, bool dark, IBrush? defaultStroke)
    {
        if (style?.Glow is not { } glow)
        {
            return null;
        }

        var colour = glow.Colour?.StopsFor(dark)?[0]
                     ?? style.Stroke?.StopsFor(dark)?[0]
                     ?? (defaultStroke as ISolidColorBrush)?.Color;
        return colour is { } c
            ? new DropShadowEffect
            {
                OffsetX = 0,
                OffsetY = 0,
                BlurRadius = glow.Radius,
                Color = c,
                Opacity = glow.Opacity
            }
            : null;
    }

    /// <summary>The offset drop shadow the frame casts, or null when the style has none.</summary>
    public static DropShadowEffect? BuildShadow(OrnamentStyle? style, bool dark) =>
        style?.Shadow is { } shadow
            ? new DropShadowEffect
            {
                OffsetX = shadow.X,
                OffsetY = shadow.Y,
                BlurRadius = shadow.Radius,
                Color = shadow.Colour?.StopsFor(dark)?[0] ?? Colors.Black,
                Opacity = shadow.Opacity
            }
            : null;

    private static void PaintImage(DrawingContext context, Size size, OrnamentImage? image, bool dark, bool centre)
    {
        if (image is null || (dark ? image.Dark : image.Light) is not { } bitmap)
        {
            return;
        }

        foreach (var part in OrnamentLayout.NineSlice(size, bitmap.PixelSize, image.Slice, image.Scale, image.Edges))
        {
            if (part.IsCentre == centre && (!part.IsCentre || image.FillCentre))
            {
                context.DrawImage(bitmap, part.Source, part.Dest);
            }
        }
    }

    private static Pen MakePen(IBrush brush, double thickness) =>
        new(brush, thickness)
        {
            LineJoin = PenLineJoin.Round,
            LineCap = PenLineCap.Round
        };

    // Collects every shape the frame draws as (geometry, placement) stamps plus straight lines, in frame space,
    // so painting is one pass over fills and one over strokes.
    private static Plan BuildPlan(Size size, OrnamentStyle? style, double thickness, double cornerSize)
    {
        var plan = new Plan();
        var half = thickness / 2.0; // sit the stroke inside the bounds, like a Border
        var defaultCorner = style?.Corner ?? BuildDefaultArc(cornerSize);

        AddLayer(plan, size, half, cornerSize, style, defaultCorner, outer: true);
        if (style is { Gap: > 0 })
        {
            AddLayer(plan, size, half + style.Gap, cornerSize, style, defaultCorner, outer: false);
        }

        // Corner accents are stamped once per corner, whatever the double line does.
        var (w, h) = (size.Width, size.Height);
        Matrix[] accentPlacements =
        [
            Matrix.CreateTranslation(half, half),
            Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(w - half, half),
            Matrix.CreateScale(-1, -1) * Matrix.CreateTranslation(w - half, h - half),
            Matrix.CreateScale(1, -1) * Matrix.CreateTranslation(half, h - half)
        ];
        foreach (var placement in accentPlacements)
        {
            plan.AddFill(style?.AccentFill, placement);
            plan.AddStroke(style?.Accent, placement);
        }

        return plan;
    }

    // One concentric ring: the (mirrored) corner at each corner plus the edges between. The outer ring also
    // carries the centre motif and the tiled pattern; the inner ring is plain lines and corners.
    private static void AddLayer(
        Plan plan, Size size, double inset, double cs, OrnamentStyle? style, Geometry defaultCorner, bool outer)
    {
        var (w, h) = (size.Width, size.Height);

        // The one authored top-left corner, mirrored into each corner; its (cs,0) and (0,cs) endpoints land
        // exactly where the straight edges begin on every side.
        var corners = style?.Corners;
        (OrnamentShape? Override, Matrix Placement)[] cornerStamps =
        [
            (corners?.TopLeft, Matrix.CreateTranslation(inset, inset)),
            (corners?.TopRight, Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(w - inset, inset)),
            (corners?.BottomRight, Matrix.CreateScale(-1, -1) * Matrix.CreateTranslation(w - inset, h - inset)),
            (corners?.BottomLeft, Matrix.CreateScale(1, -1) * Matrix.CreateTranslation(inset, h - inset))
        ];
        foreach (var (shape, placement) in cornerStamps)
        {
            plan.AddStroke(shape?.Line ?? defaultCorner, placement);
            if (outer)
            {
                plan.AddFill(shape?.Fill ?? style?.CornerFill, placement);
            }
        }

        // Each edge runs between the corner boxes, rotated so +y always points into the frame.
        (Point Start, Point End, double Turns)[] edges =
        [
            (new Point(inset + cs, inset), new Point(w - inset - cs, inset), 0),
            (new Point(w - inset, inset + cs), new Point(w - inset, h - inset - cs), 1),
            (new Point(w - inset - cs, h - inset), new Point(inset + cs, h - inset), 2),
            (new Point(inset, h - inset - cs), new Point(inset, inset + cs), 3)
        ];
        foreach (var (start, end, turns) in edges)
        {
            AddEdge(plan, start, end, turns * Quarter, outer ? style : null);
        }
    }

    // One edge from start to end. With a centre motif it leaves an EdgeSize gap at the midpoint, runs straight
    // either side and stamps the motif there; the pattern tiles the rest. A motif that does not fit leaves one
    // straight line.
    private static void AddEdge(Plan plan, Point start, Point end, double rotation, OrnamentStyle? style)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length <= 0)
        {
            return;
        }

        var (ux, uy) = (dx / length, dy / length);
        var edgeSize = style?.EdgeSize ?? 0;
        var hasMotif = (style?.Edge ?? style?.EdgeFill) is not null && edgeSize > 0 && length > edgeSize;
        var turn = Matrix.CreateRotation(rotation);

        if (hasMotif)
        {
            var reach = edgeSize / 2.0;
            var centre = new Point((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
            plan.Lines.Add((start, new Point(centre.X - ux * reach, centre.Y - uy * reach)));
            plan.Lines.Add((new Point(centre.X + ux * reach, centre.Y + uy * reach), end));
            var placement = turn * Matrix.CreateTranslation(centre.X, centre.Y);
            plan.AddFill(style!.EdgeFill, placement);
            plan.AddStroke(style.Edge, placement);
        }
        else
        {
            plan.Lines.Add((start, end));
        }

        if (style?.Pattern is { Size: > 0 } pattern)
        {
            foreach (var offset in OrnamentLayout.PatternTileStarts(length, hasMotif ? edgeSize : 0, pattern.Size, pattern.Spacing))
            {
                var placement = turn * Matrix.CreateTranslation(start.X + ux * offset, start.Y + uy * offset);
                plan.AddFill(pattern.Fill, placement);
                plan.AddStroke(pattern.Line, placement);
            }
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

    private sealed class Plan
    {
        public List<(Geometry Geometry, Matrix Placement)> Fills { get; } = [];

        public List<(Geometry Geometry, Matrix Placement)> Strokes { get; } = [];

        public List<(Point From, Point To)> Lines { get; } = [];

        public void AddFill(Geometry? geometry, Matrix placement)
        {
            if (geometry is not null)
            {
                Fills.Add((geometry, placement));
            }
        }

        public void AddStroke(Geometry? geometry, Matrix placement)
        {
            if (geometry is not null)
            {
                Strokes.Add((geometry, placement));
            }
        }
    }

    // Turns an OrnamentPaint into a brush for one placed shape. A gradient is defined across the whole frame, so
    // a shape drawn under a placement transform gets the inverse as its brush transform to stay put in frame space.
    // A gradient is laid out in frame space but drawn under the shape's placement, so the brush carries the inverse
    // placement. Avalonia applies a brush transform around TransformOrigin, which defaults to the centre of what the
    // brush fills; the inverse only undoes the placement around the origin, so the origin is pinned there.
    internal static void CarryBack(Brush brush, Matrix placement)
    {
        if (placement.IsIdentity || !placement.TryInvert(out var inverse))
        {
            return;
        }

        brush.Transform = new MatrixTransform(inverse);
        brush.TransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
    }

    private sealed class PaintSource(OrnamentPaint? paint, bool dark, Size frame, PaintSource? fallbackSource, IBrush? fallbackBrush)
    {
        private IBrush? _solid;

        // A gradient spans the frame, or with PerShape the shape's bounds once placed. Either way it is laid out
        // in frame space and carried back through the inverse placement, so the light keeps the frame's direction
        // on a mirrored corner or a rotated edge motif.
        public IBrush? For(Matrix placement, Geometry? shape = null)
        {
            if (paint?.StopsFor(dark) is not { } stops)
            {
                return fallbackSource?.For(placement, shape) ?? fallbackBrush;
            }

            if (stops.Count == 1)
            {
                return _solid ??= new ImmutableSolidColorBrush(stops[0]);
            }

            var (start, end) = paint.PerShape && shape is not null
                ? OrnamentLayout.GradientLine(shape.Bounds.TransformToAABB(placement), paint.Angle)
                : OrnamentLayout.GradientLine(frame, paint.Angle);
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(start, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(end, RelativeUnit.Absolute)
            };
            for (var i = 0; i < stops.Count; i++)
            {
                brush.GradientStops.Add(new GradientStop(stops[i], i / (double)(stops.Count - 1)));
            }

            CarryBack(brush, placement);

            return brush;
        }
    }
}
