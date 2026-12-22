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

    // The height the active animation interpolates, one write per render frame. Driving the animation through
    // an Avalonia Animation on this property runs it on the compositor's frame clock (vsync-aligned) rather
    // than a UI-thread DispatcherTimer, which beats against the display refresh and backs up behind other UI
    // work — both of which read as the stepping/stutter a timer-driven size animation shows. Internal only:
    // it is set solely by our own animation and mirrored into _animatedHeight in OnPropertyChanged.
    private static readonly StyledProperty<double> AnimatedHeightValueProperty =
        AvaloniaProperty.Register<AnimatedHeightContentControl, double>("AnimatedHeightValue");
    private double? _animatedHeight; // non-null only while an animation is running

    private bool _animating; // true while our frame-clock animation owns _animatedHeight
    private double _animationEndHeight; // the height the active animation is interpolating toward
    private bool _animationPending; // a within-content post is queued
    private bool _constrained; // host offered less height than natural — fill it, let content scroll
    private CancellationTokenSource? _cts;
    private double _displayedHeight; // height last committed to the screen
    private double _lastNatural = -1; // natural height at the previous measure (-1 = never measured)
    private double _lastWidth = -1; // available width at the previous measure (-1 = never measured)
    private double _naturalHeight; // most recent unconstrained natural height

    public AnimatedHeightContentControl()
    {
        ClipToBounds = true;

        // Stretch the content to whatever height we arrange the presenter at. Without this the
        // inner ContentPresenter re-expands the content to its natural height even when we give it
        // a smaller (host-constrained) rect, so a tall list pushes an Auto footer past the clip.
        VerticalContentAlignment = VerticalAlignment.Stretch;
    }

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _constrained = false;

        // First measure at infinite height so _naturalHeight is the true unconstrained size —
        // this drives the within-content growth animation regardless of the host's constraint.
        var natural = base.MeasureOverride(new Size(availableSize.Width, double.PositiveInfinity));
        var previousNatural = _lastNatural;
        var previousWidth = _lastWidth;
        _naturalHeight = natural.Height;
        _lastNatural = natural.Height;
        _lastWidth = availableSize.Width;

        // Decide the height to report to the host.
        double reported;

        if (_animatedHeight.HasValue)
        {
            // Animating: honour the transient clamp. Leave the content measured at its natural
            // height (above) so it isn't squished as the clip slides — ArrangeOverride lays it
            // out full-height and ClipToBounds hides the overflow.
            return natural.WithHeight(_animatedHeight.Value);
        }

        if (!IsOpen)
        {
            reported = 0;
        }
        else if (!double.IsInfinity(availableSize.Height) && _naturalHeight > availableSize.Height)
        {
            // Host offers less than our content wants (e.g. a * grid row of a shrinking window).
            // Fill exactly what's offered; the shortfall must not be mistaken for within-content
            // growth to animate, so skip the detection below.
            _constrained = true;
            reported = availableSize.Height;
        }
        else if (WidthStable(availableSize.Width, previousWidth) && !_animationPending && IsLoaded &&
                 _displayedHeight > 1 && previousNatural >= 0 &&
                 Math.Abs(_naturalHeight - previousNatural) > 1)
        {
            // Open, fits, width held steady, and the content's own natural height changed between
            // measures (e.g. CBR ↔ VBR toggling rows): animate to it. Compared against the *previous
            // natural*, never the displayed height, so a constraining host never re-triggers this
            // forever. The width guard keeps a *reflow* out of this path: while the available width
            // is changing (the editor panel sliding open animates its column width, or the window is
            // being resized), the content simply re-wraps to each width and its per-frame height
            // deltas must be applied immediately — otherwise every frame launches a fresh 350 ms
            // animation and they fight, which reads as the panel's height "jumping around" as it
            // settles. Reflow falls through to the else below and is reported at once.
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
        else
        {
            reported = _naturalHeight;
        }

        // Only when reporting LESS than natural (host-constrained, or closed): re-measure the
        // content at the reduced height. The infinite measure above left a tall * child (e.g. a
        // list) sized for natural height, which would overflow and push an Auto footer past the
        // clip. Measuring at the real height makes the * child shrink (and scroll) while the Auto
        // footer keeps its height — so the footer stays on-screen.
        //
        // When reporting the full natural height there is nothing to shrink, so we must NOT plant
        // a finite constraint here: hosts like SectionPanel wrap our content in a "*,Auto" grid,
        // and a finite constraint caps that * row at the current height. Later within-content
        // growth (a row toggling visible) would then be clamped by the grid and never propagate
        // back up to re-trigger growth detection — the panel would stay stuck until a full
        // re-layout. Leaving the content measured at its natural height keeps the * row unbounded
        // so growth flows through.
        if (reported < _naturalHeight)
        {
            base.MeasureOverride(new Size(availableSize.Width, reported));
        }

        return natural.WithHeight(reported);
    }

    // True when this measure's available width matches the previous measure's, so a natural-height
    // change is a genuine content edit rather than a re-wrap to a new width. A never-measured (-1) or
    // infinite width counts as unstable, so the very first measure and any unconstrained-width pass
    // never mistake their height for content growth to animate.
    private static bool WidthStable(double width, double previousWidth) =>
        previousWidth >= 0 && !double.IsInfinity(width) && Math.Abs(width - previousWidth) <= 1;

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Track what height is actually being shown so within-content detection has a
        // reliable baseline.  Skip while animating (finalSize is the transient clamp) and
        // while constrained (finalSize is the clamped fit, not our natural height — recording
        // it would make a later return to a roomy host look like content growth and animate).
        if (!_animatedHeight.HasValue && !_constrained)
        {
            _displayedHeight = finalSize.Height;
        }

        if (Presenter is { } p)
        {
            // While animating, arrange the content at its full natural height so controls are
            // not squished as the clip height slides — ClipToBounds hides the overflow.  When
            // idle, arrange at the final size so a host that constrains us lays the content out
            // within the available height (Auto footer stays visible, * list scrolls) instead
            // of overflowing past the bottom edge.
            var height = _animatedHeight.HasValue
                ? Math.Max(p.DesiredSize.Height, finalSize.Height)
                : finalSize.Height;
            p.Arrange(new Rect(0, 0, finalSize.Width, height));
            return finalSize;
        }

        return base.ArrangeOverride(finalSize);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == AnimatedHeightValueProperty)
        {
            // Each animation frame lands here (on the render frame clock); mirror it into the transient clamp
            // MeasureOverride honours. Guarded by _animating so a stale FillMode-retained value can't move us.
            if (_animating)
            {
                var value = change.GetNewValue<double>();
                _animatedHeight = value;
                InvalidateMeasure();

                // Release the clamp only once the interpolation has actually reached the end height — NOT when
                // RunAsync's Task happens to complete, which can resolve before the laid-out height has caught
                // up and would snap the panel the rest of the way. The last sub-pixel is imperceptible, so a
                // small epsilon settles it cleanly.
                if (Math.Abs(value - _animationEndHeight) < 0.5)
                {
                    _animating = false;
                    _animatedHeight = null;
                    _displayedHeight = _animationEndHeight;
                    InvalidateMeasure();
                }
            }

            return;
        }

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
            // Pinned first, exactly as the open path is. Without it there is a window between IsOpen
            // going false and the animation's first frame arriving, and any layout pass inside that
            // window takes the `!IsOpen` branch in MeasureOverride and reports zero — so the content
            // collapses in one frame and the animation then eases a height nobody can see any more.
            // Whether it shows depends on whether a measure happens to fall in that gap, which is why
            // it reads as an occasional snap on closing and never on opening.
            _animatedHeight = startHeight;
            InvalidateMeasure();
            StartAnimation(startHeight, 0);
        }
    }

    private void StartAnimation(double startHeight, double endHeight)
    {
        // Cancel any in-flight run so two animations never write AnimatedHeightValue in the same frame.
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        if (Math.Abs(endHeight - startHeight) < 1)
        {
            // Nothing to animate — release the clamp; MeasureOverride derives the resting height from IsOpen
            // (natural when open, zero when closed).
            _animating = false;
            _animatedHeight = null;
            _displayedHeight = endHeight;
            InvalidateMeasure();
            return;
        }

        // Interpolate the height on the render frame clock (vsync-aligned, so it doesn't step) over 250 ms at a
        // constant rate (linear). Each interpolated value arrives in OnPropertyChanged, which drives the layout
        // and releases the clamp when it reaches endHeight — so the settle is tied to the animation actually
        // finishing, not to RunAsync's Task resolving.
        _animating = true;
        _animationEndHeight = endHeight;

        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(250),
            Easing = new LinearEasing(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(AnimatedHeightValueProperty, startHeight)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(AnimatedHeightValueProperty, endHeight)
                    }
                }
            }
        };

        _ = animation.RunAsync(this, _cts.Token);
    }
}