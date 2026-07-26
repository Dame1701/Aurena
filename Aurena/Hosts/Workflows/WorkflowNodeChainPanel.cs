// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Lays a workflow's node cards out across the full width of its row: the first card pinned to the left
///     edge, the last to the right, and the remainder spread so every gap between cards is identical.
///     <para>
///         A <see cref="UniformGrid" /> cannot do this — equal <i>cells</i> leave the last card short of the
///         right edge, and right-aligning it in its cell makes the final gap twice the others. Each card is
///         given its gap as trailing width (its template stretches the connector across it), so the arrows
///         lengthen to absorb the slack while the cards themselves stay a constant size.
///     </para>
/// </summary>
internal sealed class WorkflowNodeChainPanel : Panel
{
    /// <summary>The fixed card-body width, owned by the card itself.</summary>
    private const double CardWidth = WorkflowNodeCard.BodyWidth;

    /// <summary>Enough gap for the two port pills that hang into it (~53px each) plus a visible arrow.</summary>
    private const double MinimumGap = 135d;

    protected override Size MeasureOverride(Size availableSize)
    {
        var gap = GapFor(availableSize.Width);
        var height = 0d;

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            child.Measure(new Size(SlotWidth(i, gap), availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        // Claim the row's width when it is finite; otherwise fall back to the chain's natural span so the
        // panel still measures sensibly (a design-time or unconstrained pass).
        var width = double.IsInfinity(availableSize.Width)
            ? Children.Count * CardWidth + Math.Max(Children.Count - 1, 0) * MinimumGap
            : availableSize.Width;

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var gap = GapFor(finalSize.Width);
        var x = 0d;

        for (var i = 0; i < Children.Count; i++)
        {
            var slot = SlotWidth(i, gap);
            Children[i].Arrange(new Rect(x, 0, slot, finalSize.Height));
            x += slot;
        }

        return finalSize;
    }

    // The gap that makes the cards span exactly the available width. Below the minimum the chain would
    // overlap, so it stops shrinking and simply overflows — a workflow that long is a V2 concern.
    private double GapFor(double availableWidth)
    {
        if (Children.Count < 2 || double.IsInfinity(availableWidth))
        {
            return MinimumGap;
        }

        var slack = availableWidth - (Children.Count * CardWidth);
        return Math.Max(slack / (Children.Count - 1), MinimumGap);
    }

    // Every card but the last carries its trailing gap, which its connector stretches across.
    private double SlotWidth(int index, double gap) =>
        index == Children.Count - 1 ? CardWidth : CardWidth + gap;
}
