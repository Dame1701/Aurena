// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    private IBrush? _backgroundBrush;
    private int _cachedBarCount = -1;
    private ThemeVariant? _cachedTheme;
    private IBrush? _fillBrush;
    private IBrush? _labelBrush;
    private float[]? _levelBuffer;
    private float[]? _peakBuffer;
    private IBrush? _peakBrush;
    private Typeface _typeface;

    public VuBarsControl()
    {
        _ticker = FrameTicker.ForVisual(this, OnFrame, "VU meter");
    }

    static VuBarsControl()
    {
        AffectsRender<VuBarsControl>(MeterProperty);
        AffectsRender<VuBarsControl>(ShowLabelsProperty);
        AffectsRender<VuBarsControl>(ShowBarBackgroundProperty);
        AffectsRender<VuBarsControl>(BarCountProperty);
        AffectsRender<VuBarsControl>(BarWidthRatioProperty);
        IsActiveProperty.Changed.AddClassHandler<VuBarsControl>((o, e) => o.OnIsActiveChanged((bool)e.NewValue!));
        DimOpacityProperty.Changed.AddClassHandler<VuBarsControl>((o, _) => o.ApplyFade(instant: true));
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

        // Resolve display count and resample source band data if needed.
        var requestedCount = BarCount;
        var n = requestedCount > 0 ? requestedCount : bands.Length;

        EnsureBuffers(n);
        var levels = _levelBuffer!;
        var peaks = _peakBuffer!;
        ResampleLevels(bands, levels, peak: false);
        ResampleLevels(bands, peaks, peak: true);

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

            DrawFillBar(context, _fillBrush!, x, barW, barAreaH, levels[i]);
            DrawPeakMarker(context, _peakBrush!, x, barW, barAreaH, peaks[i]);

            if (showLabels && n == bands.Length)
            {
                DrawFrequencyLabel(context, _labelBrush!, _typeface, bands[i].FrequencyLabel, x, barW, barAreaH);
            }
        }
    }

    // The gradient is relative to each bar's bounding box, so a single brush instance is correct for every
    // bar — it never needed to be rebuilt per bar, let alone per frame.
    private void EnsureBrushes()
    {
        if (_fillBrush != null && Equals(_cachedTheme, ActualThemeVariant))
        {
            return;
        }

        _cachedTheme = ActualThemeVariant;

        var accent = (ResolveBrush("SemiColorPrimary") as ISolidColorBrush)?.Color
                     ?? Color.Parse("#6495ED");

        // Vertical accent gradient per bar: hot at the top of the fill, fading to a dimmer
        // base. RelativeToBoundingBox maps the gradient onto each drawn rectangle, so every
        // bar reads top-bright→bottom-dim regardless of its height.
        _fillBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Lighten(accent, 0.28), 0.0),
                new GradientStop(accent, 0.55),
                new GradientStop(Darken(accent, 0.38), 1.0)
            }
        }.ToImmutable();

        _backgroundBrush = ResolveBrush("AurenaVuMeterBackgroundBrush")
                           ?? new SolidColorBrush(Color.Parse("#252528"));
        _peakBrush = ResolveBrush("SemiColorPrimaryPointerover")
                     ?? new SolidColorBrush(Color.Parse("#90B8FF"));
        _labelBrush = Brushes.Gray;
        _typeface = new Typeface(FontFamily.Default);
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

    /// <summary>Blends <paramref name="c" /> toward white by <paramref name="amount" /> (0–1).</summary>
    private static Color Lighten(Color c, double amount) =>
        Color.FromArgb(
            c.A,
            (byte)Math.Clamp(c.R + (255 - c.R) * amount, 0, 255),
            (byte)Math.Clamp(c.G + (255 - c.G) * amount, 0, 255),
            (byte)Math.Clamp(c.B + (255 - c.B) * amount, 0, 255));

    /// <summary>Blends <paramref name="c" /> toward black by <paramref name="amount" /> (0–1).</summary>
    private static Color Darken(Color c, double amount) =>
        Color.FromArgb(
            c.A,
            (byte)Math.Clamp(c.R * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.G * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.B * (1 - amount), 0, 255));
}
