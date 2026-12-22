// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Styling;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     A height accordion for a section of the Workflows tab. When <see cref="ExpandedProperty" /> flips, the
///     target's <see cref="Layoutable.MaxHeight" /> animates between 0 and its natural content height (with a
///     matching opacity fade), so a section gaining or losing content grows and collapses smoothly instead of
///     popping — and, unlike a fixed <c>MaxHeight</c> transition, the target is the real content height, so the
///     timing is right for one row or many.
///     <para>
///         The natural height is measured on each expand (the items realise during <c>Measure</c>), then the cap
///         is released to unbounded once open so later additions are not clipped. The target must set
///         <c>ClipToBounds</c> so its content is masked while the height animates, and start collapsed
///         (<c>MaxHeight=0</c>, <c>Opacity=0</c>) so an initially-empty section holds no space.
///     </para>
/// </summary>
internal sealed class Accordion
{
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(750);

    public static readonly AttachedProperty<bool> ExpandedProperty =
        AvaloniaProperty.RegisterAttached<Accordion, Control, bool>("Expanded");

    // The in-flight animation for a target, cancelled if Expanded flips again before it finishes.
    private static readonly AttachedProperty<CancellationTokenSource?> RunProperty =
        AvaloniaProperty.RegisterAttached<Accordion, Control, CancellationTokenSource?>("Run");

    static Accordion()
    {
        ExpandedProperty.Changed.AddClassHandler<Control>((target, e) => Animate(target, (bool)e.NewValue!));
    }

    private Accordion()
    {
    }

    public static void SetExpanded(Control target, bool value) => target.SetValue(ExpandedProperty, value);

    public static bool GetExpanded(Control target) => target.GetValue(ExpandedProperty);

    private static void Animate(Control target, bool expanded) => _ = AnimateAsync(target, expanded);

    private static async Task AnimateAsync(Control target, bool expanded)
    {
        target.GetValue(RunProperty)?.Cancel();
        var cts = new CancellationTokenSource();
        target.SetValue(RunProperty, cts);

        double from;
        double to;
        if (expanded)
        {
            // Let the content realise at its natural height (Measure builds the item containers), then grow to it.
            target.MaxHeight = double.PositiveInfinity;
            var width = target.Bounds.Width > 0 ? target.Bounds.Width : double.PositiveInfinity;
            target.Measure(new Size(width, double.PositiveInfinity));
            from = 0d;
            to = target.DesiredSize.Height;
        }
        else
        {
            from = target.Bounds.Height;
            to = 0d;
        }

        var animation = new Animation
        {
            Duration = Duration,
            FillMode = FillMode.Forward,
            Easing = new CubicEaseInOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(Layoutable.MaxHeightProperty, from),
                        new Setter(Visual.OpacityProperty, expanded ? 0d : 1d)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(Layoutable.MaxHeightProperty, to),
                        new Setter(Visual.OpacityProperty, expanded ? 1d : 0d)
                    }
                }
            }
        };

        await animation.RunAsync(target, cts.Token);

        if (cts.IsCancellationRequested)
        {
            return;
        }

        // Settle past the animation's forward-fill: an open section releases its height cap so later content
        // changes are not clipped; a closed one stays clamped so it holds no space.
        target.MaxHeight = expanded ? double.PositiveInfinity : 0d;
        target.Opacity = expanded ? 1d : 0d;
    }
}