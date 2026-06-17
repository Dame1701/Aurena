// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveUI;

namespace Aurena.UI.Common;

/// <summary>
///     A scalable, custom-drawn control that renders 10 vertical VU bars.
///     Set <see cref="Bands" /> to the array exposed by <see cref="VuMeterViewModel" />.
///     The control subscribes to each band's level / peak and calls
///     <see cref="Avalonia.Visual.InvalidateVisual" /> automatically.
/// </summary>
internal class VuBarsControl : Control
{
    private const double BarRadius = 2.0;
    private const double LabelFontSize = 8.5;
    private const double LabelAreaHeight = 14.0;
    private const double PeakMarkerHeight = 2.0;
    private const double BarGap = 1.5;

    public static readonly StyledProperty<IReadOnlyList<VuBandViewModel>?> BandsProperty =
        AvaloniaProperty.Register<VuBarsControl, IReadOnlyList<VuBandViewModel>?>(nameof(Bands));

    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(ShowLabels), true);

    public static readonly StyledProperty<bool> ShowBarBackgroundProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(ShowBarBackground), true);

    /// <summary>
    ///     Number of bars to display.  0 (default) uses one bar per entry in <see cref="Bands" />.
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

    private readonly List<IDisposable> _bandSubscriptions = [];

    static VuBarsControl()
    {
        BandsProperty.Changed.AddClassHandler<VuBarsControl>((o, e) => o.OnBandsChanged(e));
        AffectsRender<VuBarsControl>(BandsProperty);
        AffectsRender<VuBarsControl>(ShowLabelsProperty);
        AffectsRender<VuBarsControl>(ShowBarBackgroundProperty);
        AffectsRender<VuBarsControl>(BarCountProperty);
        AffectsRender<VuBarsControl>(BarWidthRatioProperty);
    }

    public IReadOnlyList<VuBandViewModel>? Bands
    {
        get => GetValue(BandsProperty);
        set => SetValue(BandsProperty, value);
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

    // ─────────────────────────────────────────────────────────────────────────
    //  Rendering
    // ─────────────────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        var bands = Bands;
        if (bands == null || bands.Count == 0)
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
        var n = requestedCount > 0 ? requestedCount : bands.Count;
        var levels = ResampleLevels(bands, n, false);
        var peaks = ResampleLevels(bands, n, true);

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

        var accent = (ResolveBrush("SemiColorPrimary") as ISolidColorBrush)?.Color
                     ?? Color.Parse("#6495ED");
        // Vertical accent gradient per bar: hot at the top of the fill, fading to a dimmer
        // base. RelativeToBoundingBox maps the gradient onto each drawn rectangle, so every
        // bar reads top-bright→bottom-dim regardless of its height.
        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Lighten(accent, 0.28), 0.0),
                new GradientStop(accent, 0.55),
                new GradientStop(Darken(accent, 0.38), 1.0),
            },
        };
        var bgBrush = ResolveBrush("AurenaVuMeterBackgroundBrush")
                      ?? new SolidColorBrush(Color.Parse("#252528"));
        var peakBrush = ResolveBrush("SemiColorPrimaryPointerover")
                        ?? new SolidColorBrush(Color.Parse("#90B8FF"));
        IBrush labelBrush = Brushes.Gray;

        var typeface = new Typeface(FontFamily.Default);

        for (var i = 0; i < n; i++)
        {
            var x = i * (slotW + BarGap) + barInset;

            if (showBarBackground)
            {
                DrawBackgroundTrack(context, bgBrush, x, barW, barAreaH);
            }

            DrawFillBar(context, fillBrush, x, barW, barAreaH, levels[i]);
            DrawPeakMarker(context, peakBrush, x, barW, barAreaH, peaks[i]);

            if (showLabels && n == bands.Count)
            {
                DrawFrequencyLabel(context, labelBrush, typeface, bands[i].FrequencyLabel, x, barW, barAreaH);
            }
        }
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
    ///     Linearly resamples band levels to <paramref name="targetCount" /> values.
    ///     When <paramref name="targetCount" /> equals the source count the source values
    ///     are returned directly with no allocation.
    /// </summary>
    private static float[] ResampleLevels(IReadOnlyList<VuBandViewModel> bands, int targetCount, bool peak)
    {
        var src = bands.Count;
        if (targetCount == src)
        {
            // Fast path — no resampling needed.
            var direct = new float[src];
            for (var i = 0; i < src; i++)
            {
                direct[i] = peak ? bands[i].PeakLevel : bands[i].Level;
            }

            return direct;
        }

        var result = new float[targetCount];
        for (var i = 0; i < targetCount; i++)
        {
            var t = (double)i / (targetCount - 1) * (src - 1);
            var lo = (int)t;
            var hi = Math.Min(lo + 1, src - 1);
            var frac = (float)(t - lo);
            var loVal = peak ? bands[lo].PeakLevel : bands[lo].Level;
            var hiVal = peak ? bands[hi].PeakLevel : bands[hi].Level;
            result[i] = loVal * (1f - frac) + hiVal * frac;
        }

        return result;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Band subscription management
    // ─────────────────────────────────────────────────────────────────────────

    private void OnBandsChanged(AvaloniaPropertyChangedEventArgs e)
    {
        foreach (var sub in _bandSubscriptions)
        {
            sub.Dispose();
        }

        _bandSubscriptions.Clear();

        if (e.NewValue is not IReadOnlyList<VuBandViewModel> newBands)
        {
            return;
        }

        foreach (var band in newBands)
        {
            _bandSubscriptions.Add(
                band.WhenAnyValue(b => b.Level, b => b.PeakLevel)
                    .Subscribe(_ => InvalidateVisual()));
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