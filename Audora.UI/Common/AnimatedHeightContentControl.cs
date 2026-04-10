// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Audora.UI.Common;

/// <summary>
///     A <see cref="ContentControl" /> that smoothly animates its height when
///     <see cref="ContentControl.Content" /> changes, or when anything inside the
///     current content changes its own height (e.g. toggling visible rows).
/// </summary>
public class AnimatedHeightContentControl : ContentControl
{
    private double? _animatedHeight; // null = free layout; set = clamp to this value
    private bool _animationPending; // a within-content post is queued
    private CancellationTokenSource? _cts;
    private double _displayedHeight; // height last committed to the screen
    private double _naturalHeight; // most recent unconstrained natural height

    public AnimatedHeightContentControl()
    {
        ClipToBounds = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Always measure content at infinite height so _naturalHeight is the true
        // unconstrained size regardless of any active animation clamp.
        var natural = base.MeasureOverride(new Size(availableSize.Width, double.PositiveInfinity));
        _naturalHeight = natural.Height;

        // Detect height changes that originate inside the current content
        // (e.g. CBR ↔ VBR toggling IsVisible on rows within the settings view).
        // We only need to do this when we are not already animating or have a post queued,
        // and only after the initial load when we have a meaningful displayed height.
        if (!_animatedHeight.HasValue && !_animationPending && IsLoaded &&
            _displayedHeight > 1 && Math.Abs(_naturalHeight - _displayedHeight) > 1)
        {
            _animationPending = true;
            var startH = _displayedHeight;
            _animatedHeight = startH; // pin layout at current height; no visual flash

            Dispatcher.UIThread.Post(() =>
            {
                // If a content swap fired between the MeasureOverride detection and now,
                // OnPropertyChanged will have reset _animationPending to false — bail out
                // so the content-swap animation takes over cleanly.
                if (!_animationPending)
                {
                    return;
                }

                _animationPending = false;
                StartAnimation(startH, _naturalHeight);
            }, DispatcherPriority.Background);
        }

        return _animatedHeight.HasValue
            ? natural.WithHeight(_animatedHeight.Value)
            : natural;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Track what height is actually being shown so within-content detection has a
        // reliable baseline.  Only update while not animating (during animation finalSize
        // is the clamped value, not the natural height we want to animate toward).
        if (!_animatedHeight.HasValue)
        {
            _displayedHeight = finalSize.Height;
        }

        // Arrange the content presenter at its full natural height so controls are not
        // squished during the animation — ClipToBounds handles hiding the overflow.
        if (Presenter is { } p)
        {
            var naturalHeight = Math.Max(p.DesiredSize.Height, finalSize.Height);
            p.Arrange(new Rect(0, 0, finalSize.Width, naturalHeight));
            return finalSize;
        }

        return base.ArrangeOverride(finalSize);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ContentProperty && IsLoaded && Bounds.Height > 0)
        {
            var startHeight = Bounds.Height;

            // Cancel any pending within-content animation post so it doesn't fight with
            // the content-swap animation we're about to start.
            _animationPending = false;
            _animatedHeight = startHeight;
            InvalidateMeasure();

            // Post at Background priority — by then _naturalHeight has been updated by the
            // layout pass triggered by InvalidateMeasure above, so it reflects the new
            // content's unconstrained height.
            Dispatcher.UIThread.Post(
                () => StartAnimation(startHeight, _naturalHeight),
                DispatcherPriority.Background);
        }
    }

    private void StartAnimation(double startHeight, double endHeight)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        if (Math.Abs(endHeight - startHeight) < 1)
        {
            _animatedHeight = null;
            _displayedHeight = endHeight;
            InvalidateMeasure();
            return;
        }

        const double durationMs = 350;
        var startTime = DateTime.UtcNow;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            if (token.IsCancellationRequested)
            {
                timer.Stop();
                return;
            }

            var t = Math.Min((DateTime.UtcNow - startTime).TotalMilliseconds / durationMs, 1.0);
            var eased = 1.0 - Math.Pow(1.0 - t, 3); // cubic ease-out
            _animatedHeight = startHeight + (endHeight - startHeight) * eased;
            InvalidateMeasure();

            if (t >= 1.0)
            {
                // Normal completion — release the clamp and let layout settle naturally.
                timer.Stop();
                _animatedHeight = null;
                _displayedHeight = endHeight;
                InvalidateMeasure();
            }
        };

        timer.Start();
    }
}