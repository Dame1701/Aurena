// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;

namespace Aurena.UI.Common;

/// <summary>
///     The transport's position bar: a track, a fill and a scrub thumb, drawn directly.
///     <para>
///         It replaces a <see cref="Slider" /> because Avalonia's <c>Track</c> registers its
///         <c>Value</c> with <c>AffectsArrange</c> — so every position update invalidated <i>layout</i>,
///         not just the drawing, dragging the slider subtree through a measure/arrange pass before
///         anything could be painted. At playback frame rates that is a layout pass per frame for a bar
///         moving a fraction of a pixel. <see cref="FractionProperty" /> is registered with
///         <c>AffectsRender</c> instead, so an update costs one repaint and no layout at all.
///     </para>
///     <para>
///         Geometry and brushes are resolved from the same Semi resource keys the stock slider template
///         uses, so it stays visually in step with the theme (and with the volume slider beside it).
///     </para>
///     <para>
///         It is also <see cref="ICustomHitTest" />: Avalonia hit-tests a drawn visual against the geometry
///         it actually painted, which here is a 4px track line and the thumb — so a click a few pixels off
///         the line missed the bar entirely and nothing seeked, however tall the control measured. Claiming
///         the whole box is what makes <see cref="MinimumHitHeight" /> mean anything.
///     </para>
///     <para>
///         Deliberately not focusable: it is scrubbed with the pointer and has no keyboard behaviour, so a
///         tab stop here would be a focus trap that does nothing. (The <c>Slider</c> it replaced was
///         focusable, but its arrow keys only moved the thumb — the position binding was one-way and
///         nothing seeked, so the next frame snapped it back.) Give it real key handling before making it
///         focusable again.
///     </para>
/// </summary>
internal sealed class PlaybackProgressBar : Control, ICustomHitTest
{
    /// <summary>Playback position as a fraction of the track, 0–1.</summary>
    public static readonly StyledProperty<double> FractionProperty =
        AvaloniaProperty.Register<PlaybackProgressBar, double>(nameof(Fraction));

    /// <summary>
    ///     The drawn bar is only a thumb tall (~14px), which is a fiddly target for a click-to-seek. We
    ///     measure this much instead, so the pointer gets a comfortable band above and below the track;
    ///     the track and thumb stay centred in it, so nothing moves visually. Only useful together with
    ///     the <see cref="HitTest" /> below — an unpainted band is not hit-tested.
    /// </summary>
    private const double MinimumHitHeight = 28;

    private bool _isScrubbing;
    private double _scrubFraction;

    static PlaybackProgressBar()
    {
        AffectsRender<PlaybackProgressBar>(FractionProperty);
    }

    /// <inheritdoc cref="FractionProperty" />
    public double Fraction
    {
        get => GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    /// <summary>Raised when the user takes hold of the thumb — the caller freezes smooth updates.</summary>
    public event EventHandler? ScrubStarted;

    /// <summary>Raised on release with the final fraction (0–1) the user landed on.</summary>
    public event EventHandler<double>? ScrubCompleted;

    // ─────────────────────────────────────────────────────────────────────────
    //  Layout
    // ─────────────────────────────────────────────────────────────────────────

    protected override Size MeasureOverride(Size availableSize)
    {
        // Tall enough to give the thumb a comfortable hit target; the width is whatever the host offers.
        var height = Math.Max(MinimumHitHeight, Math.Max(ThumbHeight(), TrackThickness()));
        return new Size(
            double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
            height);
    }

    /// <summary>
    ///     The whole control seeks, not just the pixels it painted. Without this the click target is the
    ///     drawn geometry: a 4px track line, plus the thumb.
    /// </summary>
    /// <param name="point">The point in this control's own coordinates.</param>
    public bool HitTest(Point point)
        => new Rect(Bounds.Size).Contains(point);

    // ─────────────────────────────────────────────────────────────────────────
    //  Scrubbing
    // ─────────────────────────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (!IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isScrubbing = true;
        _scrubFraction = FractionAt(e.GetPosition(this).X);
        e.Pointer.Capture(this);
        InvalidateVisual();

        ScrubStarted?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (!_isScrubbing)
        {
            return;
        }

        _scrubFraction = FractionAt(e.GetPosition(this).X);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_isScrubbing)
        {
            return;
        }

        _isScrubbing = false;
        e.Pointer.Capture(null);

        var landed = _scrubFraction;
        Fraction = landed;
        ScrubCompleted?.Invoke(this, landed);
        e.Handled = true;
    }

    private double FractionAt(double x)
    {
        var usable = Bounds.Width - ThumbWidth();
        if (usable <= 0)
        {
            return 0;
        }

        return Math.Clamp((x - ThumbWidth() / 2.0) / usable, 0, 1);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Rendering
    // ─────────────────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var fraction = Math.Clamp(_isScrubbing ? _scrubFraction : Fraction, 0, 1);

        var thumbW = ThumbWidth();
        var thumbH = ThumbHeight();
        var trackThickness = TrackThickness();
        var trackRadius = TrackCornerRadius();

        // The thumb's centre travels between half a thumb in from each end, so it never overhangs the
        // control — the same inset the stock template's Track applies.
        var usable = Math.Max(0, w - thumbW);
        var centreX = thumbW / 2.0 + usable * fraction;
        var trackY = (h - trackThickness) / 2.0;

        var trackBrush = Resolve<IBrush>("SliderTrackBackground") ?? Brushes.DimGray;
        var fillBrush = Resolve<IBrush>("SliderTrackForeground")
                        ?? Resolve<IBrush>("SemiColorPrimary")
                        ?? Brushes.CornflowerBlue;

        context.DrawRectangle(trackBrush, null,
            new RoundedRect(new Rect(0, trackY, w, trackThickness), trackRadius));

        if (centreX > 0)
        {
            context.DrawRectangle(fillBrush, null,
                new RoundedRect(new Rect(0, trackY, centreX, trackThickness), trackRadius));
        }

        var thumbBrush = Resolve<IBrush>("SliderThumbBackground") ?? Brushes.White;
        var thumbBorder = Resolve<IBrush>("SliderThumbBorderBrush") ?? fillBrush;
        var borderThickness = Resolve<Thickness>("SliderThumbBorderThickness") is { Top: > 0 } t ? t.Top : 2.0;
        var thumbRect = new Rect(centreX - thumbW / 2.0, (h - thumbH) / 2.0, thumbW, thumbH);

        context.DrawRectangle(
            thumbBrush,
            new Pen(thumbBorder, borderThickness),
            new RoundedRect(thumbRect, ThumbCornerRadius()));
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Theme metrics
    // ─────────────────────────────────────────────────────────────────────────

    // For a horizontal slider Semi's "track width" is the track's thickness.
    private double TrackThickness()
        => Resolve<double>("SliderTrackWidth") is var v and > 0 ? v : 4.0;

    private double ThumbWidth()
        => Resolve<double>("SliderThumbWidth") is var v and > 0 ? v : 14.0;

    private double ThumbHeight()
        => Resolve<double>("SliderThumbHeight") is var v and > 0 ? v : 14.0;

    private CornerRadius TrackCornerRadius()
        => Resolve<CornerRadius>("SliderTrackCornerRadius") is { TopLeft: > 0 } r ? r : new CornerRadius(2);

    private CornerRadius ThumbCornerRadius()
        => Resolve<CornerRadius>("SliderThumbCornerRadius") is { TopLeft: > 0 } r ? r : new CornerRadius(7);

    private T? Resolve<T>(string key)
        => this.TryFindResource(key, ActualThemeVariant, out var value) && value is T typed ? typed : default;
}