// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.Hosts.Scan;

// A wrapping panel that packs its rows from the bottom up: the first items fill the bottom row — the one
// adjacent to the tab content — and any overflow stacks onto rows above. A normal WrapPanel fills top-down,
// so a partial final row lands at the bottom and leaves a gap where the content is exposed beneath the row
// above; anchoring rows to the bottom keeps the row that meets the content always full.
internal sealed class BottomFillWrapPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var rows = BuildRows(availableSize.Width, out var totalWidth, out var totalHeight);
        _ = rows;
        return new Size(totalWidth, totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rows = BuildRows(finalSize.Width, out _, out var totalHeight);

        // Row 0 (the first items) sits at the bottom; each later row stacks above it.
        var y = totalHeight;
        foreach (var row in rows)
        {
            y -= row.Height;
            var x = 0d;
            foreach (var child in row.Children)
            {
                child.Arrange(new Rect(x, y, child.DesiredSize.Width, row.Height));
                x += child.DesiredSize.Width;
            }
        }

        return finalSize;
    }

    // Greedily groups the children into rows in order, wrapping when the next child would overflow the row —
    // the same row membership a WrapPanel produces; only the vertical placement (bottom-up) differs.
    private List<Row> BuildRows(double availableWidth, out double totalWidth, out double totalHeight)
    {
        var rows = new List<Row>();
        var current = new Row();
        var maxWidth = 0d;

        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
            var width = child.DesiredSize.Width;
            if (current.Children.Count > 0 && current.Width + width > availableWidth)
            {
                rows.Add(current);
                maxWidth = Math.Max(maxWidth, current.Width);
                current = new Row();
            }

            current.Add(child);
        }

        if (current.Children.Count > 0)
        {
            rows.Add(current);
            maxWidth = Math.Max(maxWidth, current.Width);
        }

        totalWidth = double.IsInfinity(availableWidth) ? maxWidth : availableWidth;
        totalHeight = rows.Sum(r => r.Height);
        return rows;
    }

    private sealed class Row
    {
        public List<Control> Children { get; } = [];
        public double Width { get; private set; }
        public double Height { get; private set; }

        public void Add(Control child)
        {
            Children.Add(child);
            Width += child.DesiredSize.Width;
            Height = Math.Max(Height, child.DesiredSize.Height);
        }
    }
}