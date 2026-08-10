// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Carries the tab-wide node-sizing preference down to every <see cref="WorkflowNodeChainPanel" /> as an
///     inherited attached property. Set once on the view root (bound to the hub VM's <c>NodesFillRow</c>), it
///     flows through the two workflow lists and their row templates to reach each panel — which is nested too
///     deep, and past a differently-typed row DataContext, for a direct binding to reach cleanly.
/// </summary>
internal sealed class WorkflowChainOptions
{
    public static readonly AttachedProperty<bool> StretchToFillProperty =
        AvaloniaProperty.RegisterAttached<WorkflowChainOptions, Control, bool>(
            "StretchToFill", defaultValue: true, inherits: true);

    // A holder for the attached property only — never instantiated.
    private WorkflowChainOptions()
    {
    }

    public static void SetStretchToFill(Control control, bool value) =>
        control.SetValue(StretchToFillProperty, value);

    public static bool GetStretchToFill(Control control) =>
        control.GetValue(StretchToFillProperty);
}

/// <summary>
///     Lays a workflow's node cards out across the full width of its row: the cards stretch equally to fill it,
///     separated by a constant gutter that holds each card's hand-off cluster (the first card at the left edge,
///     the last at the right).
///     <para>
///         A <see cref="UniformGrid" /> cannot do this — equal <i>cells</i> leave the last card short of the
///         right edge, and right-aligning it in its cell makes the final gap twice the others. Here the gutter
///         stays constant and the cards absorb the row's slack (so they grow together), floored at a minimum
///         width below which the chain overflows and the row scrolls rather than the cards shrinking to nothing.
///     </para>
/// </summary>
internal sealed class WorkflowNodeChainPanel : Panel
{
    /// <summary>The constant gutter between cards, owned by the card itself (it sizes its cluster column to it).</summary>
    private const double Gutter = WorkflowNodeCard.GutterWidth;

    /// <summary>Cards never shrink below this; a chain too long to fit at this width overflows and scrolls.</summary>
    private const double MinCardWidth = WorkflowNodeCard.MinBodyWidth;

    static WorkflowNodeChainPanel()
    {
        // The sizing mode arrives as an inherited attached property (WorkflowChainOptions), so a change to it
        // re-runs this panel's layout just as a local styled property would.
        AffectsMeasure<WorkflowNodeChainPanel>(WorkflowChainOptions.StretchToFillProperty);
        AffectsArrange<WorkflowNodeChainPanel>(WorkflowChainOptions.StretchToFillProperty);
    }

    // When true (the default) the cards stretch to fill the row and the connectors absorb the slack; when false
    // every card sits at its minimum width from the left and a chain wider than the row scrolls — the fixed-size
    // mode the footer toggle selects.
    private bool StretchToFill => WorkflowChainOptions.GetStretchToFill(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        var cardWidth = CardWidthFor(availableSize.Width);
        var height = 0d;

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            child.Measure(new Size(SlotWidth(i, cardWidth), availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        // When the cards stretch to fill, claim exactly the row's width. Deriving it from the (rounded) card
        // width times the count instead lets each card's rounding accumulate into a few pixels of phantom
        // overflow, which the ScrollViewer then clips off the last card. In fixed-size mode, or when the cards
        // are floored at their minimum (the chain genuinely overflows), report the wider natural span to scroll.
        var width = double.IsInfinity(availableSize.Width) || !StretchToFill || IsOverflowing(availableSize.Width)
            ? Children.Count * MinCardWidth + Math.Max(Children.Count - 1, 0) * Gutter
            : availableSize.Width;

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cardWidth = CardWidthFor(finalSize.Width);

        // Arrange each card between whole-pixel boundaries rather than at a fractional running offset: with
        // UseLayoutRounding on, Avalonia rounds every child's rect independently, so fractional card widths can
        // round up and push the last card a pixel or two past the panel edge, where the ScrollViewer clips it.
        // Rounding the boundaries ourselves keeps every span integral. Only when the cards fill the row is the
        // last boundary pinned to the panel edge (so the row ends flush) — in fixed mode the cards keep their
        // set width and sit left, leaving any trailing slack empty rather than stretching the last card over it.
        var pinLastToEdge = StretchToFill && !IsOverflowing(finalSize.Width);
        var edge = 0d;
        var left = 0d;

        for (var i = 0; i < Children.Count; i++)
        {
            edge += SlotWidth(i, cardWidth);
            var right = i == Children.Count - 1 && pinLastToEdge ? finalSize.Width : Math.Round(edge);
            Children[i].Arrange(new Rect(left, 0, Math.Max(right - left, 0d), finalSize.Height));
            left = right;
        }

        return finalSize;
    }

    // The card width that makes the chain span exactly the available width, floored at the minimum so a long
    // chain overflows (and scrolls) rather than the cards shrinking to nothing. Fixed-size mode pins every card
    // to that minimum regardless of the row width.
    private double CardWidthFor(double availableWidth)
    {
        if (!StretchToFill || Children.Count == 0 || double.IsInfinity(availableWidth))
        {
            return MinCardWidth;
        }

        var forCards = availableWidth - Math.Max(Children.Count - 1, 0) * Gutter;
        return Math.Max(forCards / Children.Count, MinCardWidth);
    }

    // The chain overflows when the row is too narrow to give every card its minimum width alongside the fixed
    // gutters — the point at which the cards stop stretching and the row starts scrolling instead.
    private bool IsOverflowing(double availableWidth)
    {
        if (Children.Count == 0)
        {
            return false;
        }

        var forCards = availableWidth - Math.Max(Children.Count - 1, 0) * Gutter;
        return forCards / Children.Count < MinCardWidth;
    }

    // Every card but the last carries its trailing gutter, in which its hand-off cluster is centred.
    private double SlotWidth(int index, double cardWidth) =>
        index == Children.Count - 1 ? cardWidth : cardWidth + Gutter;
}