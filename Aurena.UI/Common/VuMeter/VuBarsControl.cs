// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Aurena.UI.Threading;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Aurena.UI.Common;

/// <summary>
///     A scalable, custom-drawn control that renders the VU bars for a <see cref="VuMeterViewModel" />.
///     <para>
///         Driven by the compositor's frame clock: each rendered frame advances the meter's decay
///         simulation once and repaints once. It previously subscribed to every band's level and peak and
///         invalidated per change — 10–20 invalidations for each of the ~62 spectrum messages a second,
///         all landing on the UI thread ahead of whatever else needed to draw. Now spectrum messages only
///         store levels, and the frame clock decides when they are drawn: two messages arriving between
///         frames means the newer one is drawn and the older skipped, which for a meter is exactly right.
///     </para>
/// </summary>
internal class VuBarsControl : Control
{
    private const double BarRadius = 2.0;
    private const double LabelFontSize = 8.5;
    private const double LabelAreaHeight = 14.0;
    private const double PeakMarkerHeight = 2.0;
    private const double BarGap = 1.5;

    // Bounds on a width-derived count: enough bars to still read as a meter in a narrow window, and a
    // ceiling so a pathological width cannot turn one frame into thousands of sub-pixel rectangles.
    private const int MinAutoBarCount = 4;
    private const int MaxAutoBarCount = 512;

    // Only reached if Semi's primary brush is missing (design time); the app always registers it.
    private static readonly Color FallbackAccent = Color.Parse("#6495ED");

    private static readonly TimeSpan FadeInDuration = TimeSpan.FromSeconds(0.3); // snappier than the fade out
    private static readonly TimeSpan FadeOutDuration = TimeSpan.FromSeconds(0.8);

    public static readonly StyledProperty<VuMeterViewModel?> MeterProperty =
        AvaloniaProperty.Register<VuBarsControl, VuMeterViewModel?>(nameof(Meter));

    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(ShowLabels), true);

    public static readonly StyledProperty<bool> ShowBarBackgroundProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(ShowBarBackground), true);

    /// <summary>
    ///     Number of bars to display.  0 (default) uses one bar per source band.
    ///     Any other positive value resamples the source band data to that count via linear
    ///     interpolation, so you can set e.g. 40 or 100 for a denser decorative display.
    /// </summary>
    public static readonly StyledProperty<int> BarCountProperty =
        AvaloniaProperty.Register<VuBarsControl, int>(nameof(BarCount));

    /// <summary>
    ///     Fraction (0–1) of each column slot occupied by the drawn bar; the bar is centred in its
    ///     slot, so lowering this narrows the bars without changing their spacing or positions.
    ///     1.0 (default) fills the slot — leave it there for the transport meter.
    /// </summary>
    public static readonly StyledProperty<double> BarWidthRatioProperty =
        AvaloniaProperty.Register<VuBarsControl, double>(nameof(BarWidthRatio), 1.0);

    /// <summary>
    ///     Target width in DIPs of one bar-plus-gap slot. When positive — and <see cref="BarCount" /> is not
    ///     set, which takes precedence — the bar count is derived from the control's width each render, so a
    ///     wider window gets more bars of the same thickness rather than the same bars stretched. 0 (default)
    ///     leaves the count fixed.
    /// </summary>
    public static readonly StyledProperty<double> BarPitchProperty =
        AvaloniaProperty.Register<VuBarsControl, double>(nameof(BarPitch));

    /// <summary>
    ///     The opacity the meter fades <i>to</i> when live — the decorative dimming for this usage
    ///     (the transport meter sits far back behind the controls; the equaliser one is more present).
    ///     Applied as the control's own <see cref="Visual.Opacity" /> rather than by a second opacity on a
    ///     wrapper, so only one opacity is composited.
    /// </summary>
    public static readonly StyledProperty<double> DimOpacityProperty =
        AvaloniaProperty.Register<VuBarsControl, double>(nameof(DimOpacity), 1.0);

    /// <summary>Whether the meter is live. Fades in/out on the compositor when it changes.</summary>
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(IsActive));

    private readonly FrameTicker _ticker;

    // Per-frame drawing apparatus, rebuilt only when something it depends on changes rather than on
    // every Render: at 60 fps with two meters attached this was several hundred short-lived objects a
    // second, all identical, and the GC pressure landed on the UI thread.
    private readonly VuBarFillCache _fill = new();
    private ISolidColorBrush? _accentSource;
    private IBrush? _backgroundBrush;
    private int _cachedBarCount = -1;
    private ThemeVariant? _cachedTheme;
    private IBrush? _labelBrush;
    private float[]? _levelBuffer;
    private IBrush? _peakBrush;
    private float[]? _peakBuffer;
    private bool _resolved;
    private Typeface _typeface;

    static VuBarsControl()
    {
        AffectsRender<VuBarsControl>(MeterProperty);
        AffectsRender<VuBarsControl>(ShowLabelsProperty);
        AffectsRender<VuBarsControl>(ShowBarBackgroundProperty);
        AffectsRender<VuBarsControl>(BarCountProperty);
        AffectsRender<VuBarsControl>(BarWidthRatioProperty);
        AffectsRender<VuBarsControl>(BarPitchProperty);
        IsActiveProperty.Changed.AddClassHandler<VuBarsControl>((o, e) => o.OnIsActiveChanged((bool)e.NewValue!));
        DimOpacityProperty.Changed.AddClassHandler<VuBarsControl>((o, _) => o.ApplyFade(instant: true));
    }

    public VuBarsControl()
    {
        _ticker = FrameTicker.ForVisual(this, OnFrame, "VU meter");
    }

    /// <summary>The meter this control draws. Supplies both the band data and the decay simulation.</summary>
    public VuMeterViewModel? Meter
    {
        get => GetValue(MeterProperty);
        set => SetValue(MeterProperty, value);
    }

    /// <summary>When <c>false</c> the frequency labels are omitted and bars fill the full height.</summary>
    public bool ShowLabels
    {
        get => GetValue(ShowLabelsProperty);
        set => SetValue(ShowLabelsProperty, value);
    }

    /// <summary>When <c>false</c> the dark background track behind each bar is not drawn.</summary>
    public bool ShowBarBackground
    {
        get => GetValue(ShowBarBackgroundProperty);
        set => SetValue(ShowBarBackgroundProperty, value);
    }

    /// <inheritdoc cref="BarCountProperty" />
    public int BarCount
    {
        get => GetValue(BarCountProperty);
        set => SetValue(BarCountProperty, value);
    }

    /// <inheritdoc cref="BarWidthRatioProperty" />
    public double BarWidthRatio
    {
        get => GetValue(BarWidthRatioProperty);
        set => SetValue(BarWidthRatioProperty, value);
    }

    /// <inheritdoc cref="BarPitchProperty" />
    public double BarPitch
    {
        get => GetValue(BarPitchProperty);
        set => SetValue(BarPitchProperty, value);
    }

    /// <inheritdoc cref="DimOpacityProperty" />
    public double DimOpacity
    {
        get => GetValue(DimOpacityProperty);
        set => SetValue(DimOpacityProperty, value);
    }

    /// <inheritdoc cref="IsActiveProperty" />
    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Frame clock
    // ─────────────────────────────────────────────────────────────────────────

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyFade(instant: true);
        _ticker.EnsureRequested();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _ticker.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnIsActiveChanged(bool active)
    {
        ApplyFade(instant: false);

        if (active)
        {
            _ticker.Start();
            _ticker.EnsureRequested();
        }
        // Not stopping here: the bars must keep animating down to silence after playback stops. OnFrame
        // stops the ticker once the simulation reports nothing left to move.
    }

    // The fade runs as a compositor transition rather than the view model stepping opacity frame by frame.
    // Asymmetric durations are kept by swapping the transition before the value changes.
    private void ApplyFade(bool instant)
    {
        var target = IsActive ? DimOpacity : 0.0;

        if (instant)
        {
            Transitions = null;
            Opacity = target;
            return;
        }

        Transitions =
        [
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = IsActive ? FadeInDuration : FadeOutDuration,
                Easing = new CubicEaseInOut()
            }
        ];

        Opacity = target;
    }

    private void OnFrame(TimeSpan frameStamp)
    {
        var moving = Meter?.Advance(frameStamp) ?? false;

        InvalidateVisual();

        // Requesting frames keeps the compositor rendering, so stop as soon as there is nothing left to
        // animate — an idle window must be allowed to settle.
        if (!IsActive && !moving)
        {
            _ticker.Stop();
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Rendering
    // ─────────────────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        var bands = Meter?.Bands;
        if (bands == null || bands.Length == 0)
        {
            return;
        }

        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var showLabels = ShowLabels;
        var showBarBackground = ShowBarBackground;
        var barAreaH = h - (showLabels ? LabelAreaHeight : 0);
        if (barAreaH <= 0)
        {
            return;
        }

        // Resolve display count and resample source band data if needed. An explicit BarCount wins; failing
        // that a BarPitch derives the count from the current width, so the bars keep their thickness as the
        // window grows instead of stretching.
        var requestedCount = BarCount;
        var n = requestedCount > 0
            ? requestedCount
            : ComputeBarCount(w, BarPitch) is var auto and > 0
                ? auto
                : bands.Length;

        EnsureBuffers(n);
        var levels = _levelBuffer!;
        var peaks = _peakBuffer!;
        ResampleLevels(bands, levels, false);
        ResampleLevels(bands, peaks, true);

        var totalGap = BarGap * (n - 1);
        var slotW = (w - totalGap) / n;
        if (slotW <= 0)
        {
            return;
        }

        // Bars may occupy only a fraction of their slot (centred), so columns keep their spacing
        // while the bars themselves narrow.
        var barW = slotW * Math.Clamp(BarWidthRatio, 0.05, 1.0);
        var barInset = (slotW - barW) / 2.0;

        EnsureBrushes();

        for (var i = 0; i < n; i++)
        {
            var x = i * (slotW + BarGap) + barInset;

            if (showBarBackground)
            {
                DrawBackgroundTrack(context, _backgroundBrush!, x, barW, barAreaH);
            }

            DrawFillBar(context, _fill.Fill!, x, barW, barAreaH, levels[i]);
            DrawPeakMarker(context, _peakBrush!, x, barW, barAreaH, peaks[i]);

            if (showLabels && n == bands.Length)
            {
                DrawFrequencyLabel(context, _labelBrush!, _typeface, bands[i].FrequencyLabel, x, barW, barAreaH);
            }
        }
    }

    // The resource brushes are re-resolved only when the theme variant moves — Semi registers a distinct
    // instance per variant — and the accent's colour is then read every frame off the instance held here.
    // That read is a field access rather than a resource lookup, and it is what keeps the bars following an
    // accent change: an accent is applied by recolouring the registered brush in place, so neither the
    // resource's identity nor the variant moves with it. The track and peak markers hold the live brushes
    // and follow for free; only the fill, which snapshots the colour into a gradient, needs the cache below.
    private void EnsureBrushes()
    {
        var variant = ActualThemeVariant;

        if (!_resolved || !Equals(_cachedTheme, variant))
        {
            _resolved = true;
            _cachedTheme = variant;

            _accentSource = ResolveBrush("SemiColorPrimary") as ISolidColorBrush;
            _backgroundBrush = ResolveBrush("AurenaVuMeterBackgroundBrush")
                               ?? new SolidColorBrush(Color.Parse("#252528"));
            _peakBrush = ResolveBrush("SemiColorPrimaryPointerover")
                         ?? new SolidColorBrush(Color.Parse("#90B8FF"));
            _labelBrush = Brushes.Gray;
            _typeface = new Typeface(FontFamily.Default);
        }

        _fill.Refresh(variant, _accentSource?.Color ?? FallbackAccent);
    }

    private void EnsureBuffers(int n)
    {
        if (_cachedBarCount == n && _levelBuffer != null && _peakBuffer != null)
        {
            return;
        }

        _cachedBarCount = n;
        _levelBuffer = new float[n];
        _peakBuffer = new float[n];
    }

    private static void DrawBackgroundTrack(DrawingContext context, IBrush brush, double x, double barW,
        double barAreaH)
    {
        context.DrawRectangle(brush, null, new RoundedRect(new Rect(x, 0, barW, barAreaH), BarRadius));
    }

    private static void DrawFillBar(DrawingContext context, IBrush brush, double x, double barW, double barAreaH,
        float level)
    {
        var fillH = barAreaH * Math.Clamp(level, 0f, 1f);
        if (fillH < 1.0) // skip sub-pixel heights — they produce AA smear artifacts
        {
            return;
        }

        var fillRadius = Math.Min(BarRadius, fillH / 2.0);
        context.DrawRectangle(brush, null, new RoundedRect(new Rect(x, barAreaH - fillH, barW, fillH), fillRadius));
    }

    private static void DrawPeakMarker(DrawingContext context, IBrush brush, double x, double barW, double barAreaH,
        float peak)
    {
        var peakFrac = Math.Clamp(peak, 0f, 1f);
        if (peakFrac <= 0f)
        {
            return;
        }

        // Draw only with a full marker-height of clearance from the bottom; lower than that and the
        // marker reads as a border artifact along the bar's bottom edge.
        var peakY = barAreaH - barAreaH * peakFrac - PeakMarkerHeight;
        if (peakY >= PeakMarkerHeight)
        {
            context.DrawRectangle(brush, null, new Rect(x, peakY, barW, PeakMarkerHeight));
        }
    }

    private static void DrawFrequencyLabel(DrawingContext context, IBrush brush, Typeface typeface, string label,
        double x, double barW, double barAreaH)
    {
        var ft = new FormattedText(
            label,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            typeface,
            LabelFontSize,
            brush);

        context.DrawText(ft, new Point(x + (barW - ft.Width) / 2.0, barAreaH + 2));
    }

    /// <summary>
    ///     How many bars a control of <paramref name="width" /> DIPs fits at the given slot
    ///     <paramref name="pitch" />, or 0 when no pitch is set and the count is fixed instead.
    /// </summary>
    internal static int ComputeBarCount(double width, double pitch)
    {
        if (pitch <= 0 || width <= 0)
        {
            return 0;
        }

        return (int)Math.Clamp(Math.Round(width / pitch), MinAutoBarCount, MaxAutoBarCount);
    }

    /// <summary>
    ///     Linearly resamples band levels into <paramref name="destination" />, whose length is the bar
    ///     count. Fills a reused buffer rather than returning a new array — at 160 bars and 60 fps the old
    ///     two-arrays-per-render cost tens of thousands of floats a second on the UI thread.
    /// </summary>
    private static void ResampleLevels(VuBandViewModel[] bands, float[] destination, bool peak)
    {
        var src = bands.Length;
        var targetCount = destination.Length;

        if (targetCount == src)
        {
            for (var i = 0; i < src; i++)
            {
                destination[i] = peak ? bands[i].PeakLevel : bands[i].Level;
            }

            return;
        }

        for (var i = 0; i < targetCount; i++)
        {
            var t = (double)i / (targetCount - 1) * (src - 1);
            var lo = (int)t;
            var hi = Math.Min(lo + 1, src - 1);
            var frac = (float)(t - lo);
            var loVal = peak ? bands[lo].PeakLevel : bands[lo].Level;
            var hiVal = peak ? bands[hi].PeakLevel : bands[hi].Level;
            destination[i] = loVal * (1f - frac) + hiVal * frac;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Helpers
    // ─────────────────────────────────────────────────────────────────────────

    private IBrush? ResolveBrush(string resourceKey)
    {
        this.TryFindResource(resourceKey, ActualThemeVariant, out var obj);
        return obj as IBrush;
    }
}
