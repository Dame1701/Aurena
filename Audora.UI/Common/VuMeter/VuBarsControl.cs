// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveUI;

namespace Audora.UI.Common;

/// <summary>
///     A scalable, custom-drawn control that renders 10 vertical VU bars.
///     Set <see cref="Bands" /> to the array exposed by <see cref="VuMeterViewModel" />.
///     The control subscribes to each band's level / peak and calls
///     <see cref="Avalonia.Visual.InvalidateVisual" /> automatically.
/// </summary>
public class VuBarsControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<VuBandViewModel>?> BandsProperty =
        AvaloniaProperty.Register<VuBarsControl, IReadOnlyList<VuBandViewModel>?>(nameof(Bands));

    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(ShowLabels), defaultValue: true);

    public static readonly StyledProperty<bool> ShowBarBackgroundProperty =
        AvaloniaProperty.Register<VuBarsControl, bool>(nameof(ShowBarBackground), defaultValue: true);

    private const double BarRadius = 2.0;
    private const double LabelFontSize = 8.5;
    private const double LabelAreaHeight = 14.0;
    private const double PeakMarkerHeight = 2.0;
    private const double BarGap = 3.0;

    private readonly List<IDisposable> _bandSubscriptions = new();

    static VuBarsControl()
    {
        BandsProperty.Changed.AddClassHandler<VuBarsControl>((o, e) => o.OnBandsChanged(e));
        AffectsRender<VuBarsControl>(BandsProperty);
        AffectsRender<VuBarsControl>(ShowLabelsProperty);
        AffectsRender<VuBarsControl>(ShowBarBackgroundProperty);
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

    // ─────────────────────────────────────────────────────────────────────────
    //  Rendering
    // ─────────────────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        var bands = Bands;
        if (bands == null || bands.Count == 0)
            return;

        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0)
            return;

        var showLabels = ShowLabels;
        var showBarBackground = ShowBarBackground;
        var barAreaH = h - (showLabels ? LabelAreaHeight : 0);
        if (barAreaH <= 0)
            return;

        var n = bands.Count;
        var totalGap = BarGap * (n - 1);
        var barW = (w - totalGap) / n;
        if (barW <= 0)
            return;

        var fillBrush = ResolveBrush("AudoraVuMeterBarBrush")
                        ?? new SolidColorBrush(Color.Parse("#6495ED"));
        var bgBrush = ResolveBrush("AudoraVuMeterBackgroundBrush")
                      ?? new SolidColorBrush(Color.Parse("#252528"));
        var peakBrush = ResolveBrush("AudoraVuMeterPeakBrush")
                        ?? new SolidColorBrush(Color.Parse("#90B8FF"));
        IBrush labelBrush = Brushes.Gray;

        var typeface = new Typeface(FontFamily.Default);

        for (var i = 0; i < n; i++)
        {
            var band = bands[i];
            var x = i * (barW + BarGap);

            // ── Background track ─────────────────────────────────────────────
            if (showBarBackground)
                context.DrawRectangle(bgBrush, null,
                    new RoundedRect(new Rect(x, 0, barW, barAreaH), BarRadius));

            // ── Fill bar (grows from bottom) ─────────────────────────────────
            var fillH = barAreaH * Math.Clamp(band.Level, 0f, 1f);
            if (fillH > 0)
            {
                context.DrawRectangle(fillBrush, null,
                    new RoundedRect(new Rect(x, barAreaH - fillH, barW, fillH), BarRadius));
            }

            // ── Peak marker ──────────────────────────────────────────────────
            if (band.PeakLevel > 0.01f)
            {
                var peakY = barAreaH - barAreaH * Math.Clamp(band.PeakLevel, 0f, 1f) - PeakMarkerHeight;
                if (peakY >= 0)
                    context.DrawRectangle(peakBrush, null,
                        new Rect(x, peakY, barW, PeakMarkerHeight));
            }

            // ── Frequency label ──────────────────────────────────────────────
            if (showLabels)
            {
                var ft = new FormattedText(
                    band.FrequencyLabel,
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    LabelFontSize,
                    labelBrush);

                context.DrawText(ft, new Point(x + (barW - ft.Width) / 2.0, barAreaH + 2));
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Band subscription management
    // ─────────────────────────────────────────────────────────────────────────

    private void OnBandsChanged(AvaloniaPropertyChangedEventArgs e)
    {
        foreach (var sub in _bandSubscriptions)
            sub.Dispose();
        _bandSubscriptions.Clear();

        if (e.NewValue is not IReadOnlyList<VuBandViewModel> newBands)
            return;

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
}
