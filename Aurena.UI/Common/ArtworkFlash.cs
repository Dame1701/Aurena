// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;

namespace Aurena.UI.Common;

/// <summary>
///     A transient accent-coloured overlay that flashes album artwork twice to acknowledge that a rescan
///     completed — the confirmation the user otherwise never gets when nothing on disk changed. Placed over
///     the artwork (grid tile or detail header) and invisible at rest; bumping <see cref="FlashToken" />
///     plays two quick pulses and settles back to invisible. The look lives in
///     Themes/Controls/ArtworkFlash.axaml.
/// </summary>
public class ArtworkFlash : TemplatedControl
{
    // An int the owning view model increments per rescan completion. A monotonic token (not a bool) is what
    // lets consecutive rescans each replay: every increment is a distinct value change the control observes.
    public static readonly StyledProperty<int> FlashTokenProperty =
        AvaloniaProperty.Register<ArtworkFlash, int>(nameof(FlashToken));

    // Two opacity pulses (~0.2 and ~0.6 of the run), returning to invisible so no state persists after it
    // finishes. Shared across instances like the PlayingTrackGlow keyframes — the definition is immutable and
    // RunAsync spins up its own animator per run.
    private static readonly Animation DoublePulse = new()
    {
        Duration = TimeSpan.FromMilliseconds(650),
        Easing = new SineEaseInOut(),
        Children =
        {
            new KeyFrame
            {
                Cue = new Cue(0d),
                Setters =
                {
                    new Setter(OpacityProperty, 0d)
                }
            },
            new KeyFrame
            {
                Cue = new Cue(0.2d),
                Setters =
                {
                    new Setter(OpacityProperty, 0.6d)
                }
            },
            new KeyFrame
            {
                Cue = new Cue(0.4d),
                Setters =
                {
                    new Setter(OpacityProperty, 0d)
                }
            },
            new KeyFrame
            {
                Cue = new Cue(0.6d),
                Setters =
                {
                    new Setter(OpacityProperty, 0.6d)
                }
            },
            new KeyFrame
            {
                Cue = new Cue(1d),
                Setters =
                {
                    new Setter(OpacityProperty, 0d)
                }
            }
        }
    };

    private bool _attached;

    public int FlashToken
    {
        get => GetValue(FlashTokenProperty);
        set => SetValue(FlashTokenProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Flash only on a real bump of the token while on screen. The default 0 never fires (no change), and
        // a grid tile scrolled into view rebinds to its recycled view model's existing token value — the same
        // value it already held — so that raises no change either. The attachment guard stops an off-screen
        // realisation from flashing where no one would see it.
        if (change.Property == FlashTokenProperty && _attached && change.GetNewValue<int>() > 0)
        {
            _ = DoublePulse.RunAsync(this);
        }
    }
}