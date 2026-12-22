// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     Plays a short rise-and-fade entrance on a control each time it attaches to the visual tree — used on the
///     workflow row so a workflow appearing in the Active list (when it starts) or in the Recently-completed list
///     (when it finishes) slides into place instead of popping in. Attach-driven rather than a transition on the
///     row itself, because an item container is created already at its final values, so an ordinary transition
///     would never fire.
///     <para>
///         The fade runs as an <see cref="Animation" /> on the control (its completion is awaited, so the row is
///         guaranteed to settle fully opaque); the rise runs as a <see cref="Transition" /> on a throwaway
///         <see cref="TranslateTransform" />, which animates reliably on a plain property change.
///     </para>
/// </summary>
internal sealed class SlideIn
{

    /// <summary>How far below its resting place the row starts, in DIPs.</summary>
    private const double Offset = 10d;
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(700);

    public static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<SlideIn, Control, bool>("Enabled");

    static SlideIn()
    {
        EnabledProperty.Changed.AddClassHandler<Control>((target, e) =>
        {
            if ((bool)e.NewValue!)
            {
                target.AttachedToVisualTree += OnAttached;
            }
            else
            {
                target.AttachedToVisualTree -= OnAttached;
            }
        });
    }

    private SlideIn()
    {
    }

    public static void SetEnabled(Control target, bool value) => target.SetValue(EnabledProperty, value);

    public static bool GetEnabled(Control target) => target.GetValue(EnabledProperty);

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e) => _ = PlayAsync((Control)sender!);

    private static async Task PlayAsync(Control target)
    {
        // The rise: a transition on a fresh transform, driven by the plain Y change below.
        var slide = new TranslateTransform
        {
            Y = Offset
        };
        slide.Transitions =
        [
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = Duration,
                Easing = new CubicEaseOut()
            }
        ];
        target.RenderTransform = slide;
        slide.Y = 0d;

        // The fade: an animation on the control itself, awaited so the row always ends fully opaque.
        target.Opacity = 0d;
        var fade = new Animation
        {
            Duration = Duration,
            FillMode = FillMode.Forward,
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 0d)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 1d)
                    }
                }
            }
        };

        await fade.RunAsync(target);
        target.Opacity = 1d;
    }
}