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
using SkiaSharp;

namespace Aurena.Onboarding;

// A full-canvas layer that plays the onboarding card's dissolve. It draws one snapshot at a given canvas rect
// through DissolveDrawOperation and animates Progress: 0 = the snapshot is fully present, 1 = fully eroded.
// A transition = Set(old, 0) → Animate(1) [erode out] → Set(new, 1) → Animate(0) [materialise in]. Because it
// spans the whole canvas and takes an explicit rect, the outgoing and incoming cards can differ in position
// and size. The caller keeps this covering while the live card is hidden, so there is never a gap to flicker.
internal sealed class DissolveOverlay : Control
{

    // Side length (in DIPs) of the squares that dissolve as a unit — chunkier than per-pixel reads better.
    private const double BlockSize = 8;
    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<DissolveOverlay, double>(nameof(Progress));

    private SKImage? _image;
    private Rect _rect;
    private double _scale = 1;

    static DissolveOverlay()
    {
        AffectsRender<DissolveOverlay>(ProgressProperty);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    // Show a snapshot at a rect with an explicit dissolve amount. Opacity is reset to 1 so a glass hidden by
    // the previous handoff is visible again for this transition.
    //
    // The image is deliberately NOT disposed explicitly (here or in Clear): the render thread draws it through
    // a DissolveDrawOperation asynchronously from this UI thread, so freeing it here would be a use-after-free
    // (the crash this replaced). Dropping the reference lets the GC finalizer reclaim the native memory once
    // neither this control nor any in-flight draw op still holds it — a few small images per tour, so the cost
    // is negligible.
    public void Set(SKImage image, Rect rect, double scale, double progress)
    {
        _image = image;
        _rect = rect;
        _scale = scale;
        Progress = progress;
        Opacity = 1;
        InvalidateVisual();
    }

    // Animate the current snapshot's dissolve amount to a target (0 = whole, 1 = gone). FillMode.Forward is
    // essential: without it, an Avalonia animation reverts the property to its base value for one frame when it
    // finishes — so a dissolve-OUT (0→1) would snap Progress back to 0, flashing the whole card back for a
    // frame at the end before it vanishes. Forward holds the final value; the explicit set then syncs the base.
    public async Task AnimateAsync(double to, TimeSpan duration)
    {
        var animation = new Animation
        {
            Duration = duration,
            Easing = new LinearEasing(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(ProgressProperty, Progress)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(ProgressProperty, to)
                    }
                }
            }
        };

        await animation.RunAsync(this);
        Progress = to;
    }

    public void Clear()
    {
        // Drop the reference only — see Set: the render thread may still hold this image, so the GC finalizer,
        // not an explicit Dispose here, must free it.
        _image = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_image is { } image)
        {
            context.Custom(new DissolveDrawOperation(_rect, image, Progress, _scale, BlockSize));
        }
    }
}