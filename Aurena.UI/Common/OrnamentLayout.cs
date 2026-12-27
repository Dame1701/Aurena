// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena.UI.Common;

/// <summary>One piece of a 9-slice image: the source rectangle (image pixels) and where it lands (DIPs).</summary>
internal readonly record struct SliceDraw(Rect Source, Rect Dest, bool IsCentre);

/// <summary>Pure geometry for <see cref="OrnamentFrame" />, kept apart from drawing so it can be tested.</summary>
internal static class OrnamentLayout
{
    private const double Epsilon = 1e-9;

    // The area the frame is drawn in: the bounds pulled in by the inset on every side, never negative.
    public static (double Offset, Size Size) FrameArea(Size bounds, double inset)
    {
        var offset = Math.Max(0, inset);
        return (offset, new Size(Math.Max(0, bounds.Width - 2 * offset), Math.Max(0, bounds.Height - 2 * offset)));
    }

    /// <summary>
    ///     Where each whole tile starts along an edge, measured from the edge's start. Tiles sit in the straight
    ///     runs either side of the centre gap (or in the one run when there is none), centred in their run with
    ///     <paramref name="spacing" /> between neighbours, never clipped.
    /// </summary>
    public static IReadOnlyList<double> PatternTileStarts(double edgeLength, double centreGap, double tileSize, double spacing)
    {
        if (tileSize <= 0 || edgeLength <= 0)
        {
            return [];
        }

        var gap = centreGap > 0 && edgeLength > centreGap ? centreGap : 0;
        var starts = new List<double>();
        if (gap > 0)
        {
            var run = (edgeLength - gap) / 2.0;
            AddTileRun(starts, 0, run, tileSize, spacing);
            AddTileRun(starts, run + gap, run, tileSize, spacing);
        }
        else
        {
            AddTileRun(starts, 0, edgeLength, tileSize, spacing);
        }

        return starts;
    }

    private static void AddTileRun(List<double> starts, double runStart, double runLength, double tileSize, double spacing)
    {
        var step = tileSize + Math.Max(0, spacing);
        var count = (int)Math.Floor((runLength + Math.Max(0, spacing) + Epsilon) / step);
        if (count <= 0)
        {
            return;
        }

        var used = count * tileSize + (count - 1) * Math.Max(0, spacing);
        var first = runStart + (runLength - used) / 2.0;
        for (var i = 0; i < count; i++)
        {
            starts.Add(first + i * step);
        }
    }

    /// <summary>
    ///     The gradient line that spans a frame at <paramref name="angleDegrees" /> (0 left-to-right, 90
    ///     top-to-bottom): through the centre, long enough that the corners take the end colours.
    /// </summary>
    public static (Point Start, Point End) GradientLine(Rect area, double angleDegrees)
    {
        var (start, end) = GradientLine(area.Size, angleDegrees);
        return (start + area.TopLeft, end + area.TopLeft);
    }

    public static (Point Start, Point End) GradientLine(Size frame, double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;
        var dx = Math.Cos(radians);
        var dy = Math.Sin(radians);
        var reach = (Math.Abs(dx) * frame.Width + Math.Abs(dy) * frame.Height) / 2.0;
        var centre = new Point(frame.Width / 2.0, frame.Height / 2.0);
        return (new Point(centre.X - dx * reach, centre.Y - dy * reach), new Point(centre.X + dx * reach, centre.Y + dy * reach));
    }

    /// <summary>
    ///     Splits a 9-slice image over a frame. Corners keep their pixel size divided by <paramref name="scale" />;
    ///     edges stretch to the run, or repeat whole tiles with the last one clipped to the run; the centre
    ///     always stretches. Slices that would have no room are left out.
    /// </summary>
    public static IReadOnlyList<SliceDraw> NineSlice(
        Size frame, PixelSize image, Thickness slice, double scale, OrnamentImageEdges edges)
    {
        var s = scale > 0 ? scale : 1.0;
        var left = slice.Left / s;
        var top = slice.Top / s;
        var right = slice.Right / s;
        var bottom = slice.Bottom / s;

        var srcMidW = image.Width - slice.Left - slice.Right;
        var srcMidH = image.Height - slice.Top - slice.Bottom;
        var destMidW = frame.Width - left - right;
        var destMidH = frame.Height - top - bottom;
        var rightX = frame.Width - right;
        var bottomY = frame.Height - bottom;
        var srcRightX = image.Width - slice.Right;
        var srcBottomY = image.Height - slice.Bottom;

        var parts = new List<SliceDraw>(8);
        void Add(Rect source, Rect dest, bool centre = false)
        {
            if (source.Width > 0 && source.Height > 0 && dest.Width > 0 && dest.Height > 0)
            {
                parts.Add(new SliceDraw(source, dest, centre));
            }
        }

        Add(new Rect(0, 0, slice.Left, slice.Top), new Rect(0, 0, left, top));
        Add(new Rect(srcRightX, 0, slice.Right, slice.Top), new Rect(rightX, 0, right, top));
        Add(new Rect(srcRightX, srcBottomY, slice.Right, slice.Bottom), new Rect(rightX, bottomY, right, bottom));
        Add(new Rect(0, srcBottomY, slice.Left, slice.Bottom), new Rect(0, bottomY, left, bottom));

        AddRun(parts, edges, new Rect(slice.Left, 0, srcMidW, slice.Top), new Rect(left, 0, destMidW, top), s, horizontal: true);
        AddRun(parts, edges, new Rect(slice.Left, srcBottomY, srcMidW, slice.Bottom), new Rect(left, bottomY, destMidW, bottom), s, horizontal: true);
        AddRun(parts, edges, new Rect(0, slice.Top, slice.Left, srcMidH), new Rect(0, top, left, destMidH), s, horizontal: false);
        AddRun(parts, edges, new Rect(srcRightX, slice.Top, slice.Right, srcMidH), new Rect(rightX, top, right, destMidH), s, horizontal: false);

        Add(new Rect(slice.Left, slice.Top, srcMidW, srcMidH), new Rect(left, top, destMidW, destMidH), centre: true);
        return parts;
    }

    private static void AddRun(List<SliceDraw> parts, OrnamentImageEdges edges, Rect source, Rect dest, double scale, bool horizontal)
    {
        if (source.Width <= 0 || source.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
        {
            return;
        }

        if (edges == OrnamentImageEdges.Stretch)
        {
            parts.Add(new SliceDraw(source, dest, false));
            return;
        }

        var tile = (horizontal ? source.Width : source.Height) / scale;
        var runLength = horizontal ? dest.Width : dest.Height;
        var count = (int)Math.Ceiling(runLength / tile - Epsilon);
        for (var i = 0; i < count; i++)
        {
            var offset = i * tile;
            var length = Math.Min(tile, runLength - offset);
            parts.Add(horizontal
                ? new SliceDraw(
                    new Rect(source.X, source.Y, length * scale, source.Height),
                    new Rect(dest.X + offset, dest.Y, length, dest.Height), false)
                : new SliceDraw(
                    new Rect(source.X, source.Y, source.Width, length * scale),
                    new Rect(dest.X, dest.Y + offset, dest.Width, length), false));
        }
    }
}
