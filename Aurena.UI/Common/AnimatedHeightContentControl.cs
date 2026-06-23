// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aurena.UI.Common;

/// <summary>
///     A <see cref="ContentControl" /> that smoothly animates its height when
///     <see cref="ContentControl.Content" /> changes, when anything inside the
///     current content changes its own height (e.g. toggling visible rows), or
///     when <see cref="IsOpen" /> is toggled to expand/collapse the content.
/// </summary>
/// <remarks>
///     Height is always derived from a live measure of the content: while open and
///     idle the control reports its natural height, so content that grows afterwards
///     simply reflows — there is no cached height cap to leave stale.  While closed it
///     reports zero.  Animations only ever clamp height transiently, never permanently.
/// </remarks>
public class AnimatedHeightContentControl : ContentControl
{
    /// <summary>
    ///     Whether the content is expanded.  Defaults to <c>true</c>.  Toggling this
    ///     animates the content open (to its natural height) or closed (to zero).
    /// </summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<AnimatedHeightContentControl, bool>(nameof(IsOpen), true);

    private double? _animatedHeight; // non-null only while an animation is running
    private bool _animationPending; // a within-content post is queued
    private CancellationTokenSource? _cts;
    private double _displayedHeight; // height last committed to the screen
    private double _naturalHeight; // most recent unconstrained natural height

    public AnimatedHeightContentControl()
    {
        ClipToBounds = true;
    }

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // Always measure content at infinite height so _naturalHeight is the true
        // unconstrained size regardless of any active animation clamp.
        var natural = base.MeasureOverride(new Size(availableSize.Width, double.PositiveInfinity));
        _naturalHeight = natural.Height;

        // While an animation runs, honour its transient clamp.
        if (_animatedHeight.HasValue)
        {
            return natural.WithHeight(_animatedHeight.Value);
        }

        // Closed steady state: report zero. (ClipToBounds hides the content.)
        if (!IsOpen)
        {
            return natural.WithHeight(0);
        }

        // Open and idle: detect height changes that originate inside the current content
        // (e.g. CBR ↔ VBR toggling IsVisible on rows) and animate to the new natural height.
        // Only after the initial load when we have a meaningful displayed height.
        if (!_animationPending && IsLoaded &&
            _displayedHeight > 1 && Math.Abs(_naturalHeight - _displayedHeight) > 1)
        {
            _animationPending = true;
            var startH = _displayedHeight;
            _animatedHeight = startH; // pin layout at current height; no visual flash

            Dispatcher.UIThread.Post(() =>
            {
                // If a content swap or open/close fired between detection and now, _animationPending
                // will have been reset — bail out so that animation takes over cleanly.
                if (!_animationPending)
                {
                    return;
                }

                _animationPending = false;
                StartAnimation(startH, _naturalHeight);
            }, DispatcherPriority.Background);

            return natural.WithHeight(startH);
        }

        return natural;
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

        if (change.Property == IsOpenProperty)
        {
            AnimateOpenState((bool)change.NewValue!);
            return;
        }

        if (change.Property == ContentProperty && IsOpen && IsLoaded && Bounds.Height > 0)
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

    private void AnimateOpenState(bool open)
    {
        // Cancel any queued within-content animation; the open/close takes precedence.
        _animationPending = false;

        if (!IsLoaded)
        {
            // No animation before the first layout — MeasureOverride derives height from IsOpen.
            _animatedHeight = null;
            InvalidateMeasure();
            return;
        }

        var startHeight = Bounds.Height;
        if (open)
        {
            // Pin at the current height, then start once a measure pass has refreshed
            // _naturalHeight so we animate toward the real expanded height.
            _animatedHeight = startHeight;
            InvalidateMeasure();
            Dispatcher.UIThread.Post(
                () => StartAnimation(startHeight, _naturalHeight),
                DispatcherPriority.Background);
        }
        else
        {
            StartAnimation(startHeight, 0);
        }
    }

    private void StartAnimation(double startHeight, double endHeight)
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        if (Math.Abs(endHeight - startHeight) < 1)
        {
            // Nothing to animate — release the clamp; MeasureOverride derives the resting
            // height from IsOpen (natural when open, zero when closed).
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
            var cubicEaseOut = 1.0 - Math.Pow(1.0 - t, 3);
            _animatedHeight = startHeight + (endHeight - startHeight) * cubicEaseOut;
            InvalidateMeasure();

            if (t >= 1.0)
            {
                // Normal completion — release the clamp and let MeasureOverride settle to the
                // resting height for the current IsOpen state.
                timer.Stop();
                _animatedHeight = null;
                _displayedHeight = endHeight;
                InvalidateMeasure();
            }
        };

        timer.Start();
    }
}
