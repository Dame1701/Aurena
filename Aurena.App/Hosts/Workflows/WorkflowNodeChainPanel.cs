// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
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
            "StretchToFill", true, true);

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

    // How far the cards are stretched: 0 = fixed-width (every card at its minimum, sitting left), 1 = filling the
    // row. Toggling the footer's sizing mode flips the target between the two, and a DoubleTransition (attached
    // after the first layout, so the initial mode doesn't animate on open) eases this across, driving the card
    // and reported widths below to slide smoothly instead of snapping.
    private static readonly StyledProperty<double> StretchProgressProperty =
        AvaloniaProperty.Register<WorkflowNodeChainPanel, double>(nameof(StretchProgress), 1d);

    private bool _loaded;

    static WorkflowNodeChainPanel()
    {
        // The eased progress drives the layout; each intermediate value re-runs measure/arrange so the widths
        // animate frame by frame.
        AffectsMeasure<WorkflowNodeChainPanel>(StretchProgressProperty);
        AffectsArrange<WorkflowNodeChainPanel>(StretchProgressProperty);
    }

    private double StretchProgress
    {
        get => GetValue(StretchProgressProperty);
        set => SetValue(StretchProgressProperty, value);
    }

    // The mode this panel is heading toward, read from the inherited WorkflowChainOptions attached property: the
    // footer toggle sets it once on the view root and it flows down to every panel.
    private double TargetProgress => WorkflowChainOptions.GetStretchToFill(this) ? 1d : 0d;

    // The minimum span the chain occupies with every card at its floor width — the fixed-mode and overflow width.
    private double NaturalSpan => Children.Count * MinCardWidth + Math.Max(Children.Count - 1, 0) * Gutter;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Snap to the current mode before wiring the transition, so a panel that opens already in fixed mode
        // (a persisted preference) shows fixed cards immediately rather than animating out from the default.
        StretchProgress = TargetProgress;
        Transitions ??= new Transitions
        {
            new DoubleTransition
            {
                Property = StretchProgressProperty,
                Duration = TimeSpan.FromMilliseconds(350),
                Easing = new CubicEaseInOut()
            }
        };
        _loaded = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // A mode flip after load rides the transition to its new target; before load it was already snapped in
        // OnAttachedToVisualTree, so ignore the inheritance-time change that resolves the initial value.
        if (_loaded && change.Property == WorkflowChainOptions.StretchToFillProperty)
        {
            StretchProgress = TargetProgress;
        }
    }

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

        // Fully filling the row: claim exactly its width. Deriving it from the (rounded) card width times the
        // count instead lets each card's rounding accumulate into a few pixels of phantom overflow, which the
        // ScrollViewer then clips off the last card. When the chain genuinely overflows (or width is unknown)
        // report the natural minimum span so it scrolls. Mid-stretch, report the interpolated span so the scroll
        // extent — and therefore the scrollbar — slides in step with the cards rather than jumping at the flip.
        double width;
        if (double.IsInfinity(availableSize.Width) || IsOverflowing(availableSize.Width))
        {
            width = NaturalSpan;
        }
        else if (StretchProgress >= 1d)
        {
            width = availableSize.Width;
        }
        else
        {
            width = Children.Count * cardWidth + Math.Max(Children.Count - 1, 0) * Gutter;
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cardWidth = CardWidthFor(finalSize.Width);

        // Arrange each card between whole-pixel boundaries rather than at a fractional running offset: with
        // UseLayoutRounding on, Avalonia rounds every child's rect independently, so fractional card widths can
        // round up and push the last card a pixel or two past the panel edge, where the ScrollViewer clips it.
        // Rounding the boundaries ourselves keeps every span integral. Only when the cards fully fill the row is
        // the last boundary pinned to the panel edge (so the row ends flush) — mid-stretch and in fixed mode the
        // cards keep their computed width and sit left, leaving any trailing slack empty.
        var pinLastToEdge = StretchProgress >= 1d && !IsOverflowing(finalSize.Width);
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

    // The card width for the current stretch: interpolated between the minimum (fixed) and the fill width that
    // makes the chain span exactly the available width. The fill width is floored at the minimum so a long chain
    // overflows (and scrolls) rather than the cards shrinking to nothing — when it's floored, both ends of the
    // interpolation are the minimum, so a genuinely overflowing chain doesn't animate.
    private double CardWidthFor(double availableWidth)
    {
        if (Children.Count == 0 || double.IsInfinity(availableWidth))
        {
            return MinCardWidth;
        }

        var forCards = availableWidth - Math.Max(Children.Count - 1, 0) * Gutter;
        var fillWidth = Math.Max(forCards / Children.Count, MinCardWidth);
        return MinCardWidth + Math.Clamp(StretchProgress, 0d, 1d) * (fillWidth - MinCardWidth);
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