// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Ripper.Plugin.TrackSplitter.Controls;

/// <summary>
///     Custom control that renders an audio waveform with draggable split-point markers.
///     The waveform is drawn as a filled StreamGeometry polygon (standard Avalonia rendering,
///     no Skia dependency) and rebuilt only when samples or control width change.
/// </summary>
public class TrackTimelineControl : Control
{
    private const double MarkerWidth  = 2.0;
    private const double HandleHeight = 12.0;
    private const double HandleWidth  = 10.0;

    public static readonly StyledProperty<TimeSpan> DurationProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(Duration));

    public static readonly StyledProperty<ObservableCollection<TimeSpan>> SplitPointsProperty =
        AvaloniaProperty.Register<TrackTimelineControl, ObservableCollection<TimeSpan>>(
            nameof(SplitPoints), []);

    public static readonly StyledProperty<float[]> WaveformSamplesProperty =
        AvaloniaProperty.Register<TrackTimelineControl, float[]>(nameof(WaveformSamples), []);

    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.FromRgb(45,  45,  60));
    private static readonly IBrush WaveformBrush   = new SolidColorBrush(Color.FromArgb(200, 100, 160, 220));
    private static readonly IBrush MarkerBrush     = new SolidColorBrush(Color.FromRgb(74,  158, 255));
    private static readonly IBrush HandleBrush     = new SolidColorBrush(Color.FromRgb(74,  158, 255));

    // Cached waveform geometry — rebuilt when samples or width changes
    private StreamGeometry? _waveformGeometry;
    private float[]?        _geometrySamples;
    private double          _geometryWidth;

    private int _draggingIndex = -1;

    public TrackTimelineControl()
    {
        ClipToBounds = true;
    }

    public TimeSpan Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public ObservableCollection<TimeSpan> SplitPoints
    {
        get => GetValue(SplitPointsProperty);
        set => SetValue(SplitPointsProperty, value);
    }

    public float[] WaveformSamples
    {
        get => GetValue(WaveformSamplesProperty);
        set => SetValue(WaveformSamplesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SplitPointsProperty)
        {
            if (change.OldValue is ObservableCollection<TimeSpan> old)
                old.CollectionChanged -= OnSplitPointsChanged;
            if (change.NewValue is ObservableCollection<TimeSpan> updated)
                updated.CollectionChanged += OnSplitPointsChanged;
            InvalidateVisual();
        }
        else if (change.Property == WaveformSamplesProperty)
        {
            _waveformGeometry = null; // force rebuild
            InvalidateVisual();
        }
        else if (change.Property == DurationProperty || change.Property == BoundsProperty)
        {
            InvalidateVisual();
        }
    }

    private void OnSplitPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);

        context.FillRectangle(BackgroundBrush, bounds);

        var samples = WaveformSamples;
        if (samples.Length > 0 && bounds.Width > 0 && bounds.Height > 0)
        {
            var geo = GetOrBuildGeometry(samples, bounds.Width, bounds.Height);
            context.DrawGeometry(WaveformBrush, null, geo);
        }

        if (Duration <= TimeSpan.Zero)
            return;

        foreach (var point in SplitPoints)
        {
            var x = TimeToX(point);
            context.FillRectangle(MarkerBrush,
                new Rect(x - MarkerWidth / 2, 0, MarkerWidth, bounds.Height));
            context.FillRectangle(HandleBrush,
                new Rect(x - HandleWidth / 2, 0, HandleWidth, HandleHeight));
        }
    }

    // ─── Geometry builder ────────────────────────────────────────────────────

    private StreamGeometry GetOrBuildGeometry(float[] samples, double width, double height)
    {
        if (_waveformGeometry is not null &&
            ReferenceEquals(_geometrySamples, samples) &&
            Math.Abs(_geometryWidth - width) < 0.5)
        {
            return _waveformGeometry;
        }

        var geo     = new StreamGeometry();
        var centerY = height / 2.0;
        var halfH   = centerY * 0.9;
        var pixelW  = (int)Math.Ceiling(width);

        using (var ctx = geo.Open())
        {
            // Start at left-center
            ctx.BeginFigure(new Point(0, centerY), true);

            // Top edge — left to right
            for (var px = 0; px < pixelW; px++)
            {
                var peak = SamplePeakForPixel(samples, px, pixelW);
                ctx.LineTo(new Point(px, centerY - peak * halfH));
            }

            // Right edge — top to bottom
            ctx.LineTo(new Point(pixelW - 1, centerY));

            // Bottom edge — right to left
            for (var px = pixelW - 1; px >= 0; px--)
            {
                var peak = SamplePeakForPixel(samples, px, pixelW);
                ctx.LineTo(new Point(px, centerY + peak * halfH));
            }

            ctx.EndFigure(true);
        }

        _waveformGeometry = geo;
        _geometrySamples  = samples;
        _geometryWidth    = width;
        return geo;
    }

    private static float SamplePeakForPixel(float[] samples, int px, int pixelW)
    {
        var start = (int)(px       * samples.Length / (double)pixelW);
        var end   = (int)((px + 1) * samples.Length / (double)pixelW);
        end = Math.Min(end, samples.Length);
        if (end <= start) end = start + 1;

        var peak = 0f;
        for (var i = start; i < end; i++)
            if (samples[i] > peak) peak = samples[i];
        return peak;
    }

    // ─── Pointer handling ─────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Duration <= TimeSpan.Zero || SplitPoints.Count == 0) return;

        var pos = e.GetPosition(this);
        _draggingIndex = FindMarkerAt(pos.X);
        if (_draggingIndex >= 0)
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_draggingIndex < 0 || Duration <= TimeSpan.Zero) return;

        var x = e.GetPosition(this).X;
        SplitPoints[_draggingIndex] = XToTime(Math.Clamp(x, 0, Bounds.Width));
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingIndex >= 0)
        {
            e.Pointer.Capture(null);
            _draggingIndex = -1;
            e.Handled = true;
        }
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private int FindMarkerAt(double x)
    {
        const double hitRadius = 8.0;
        for (var i = 0; i < SplitPoints.Count; i++)
            if (Math.Abs(x - TimeToX(SplitPoints[i])) <= hitRadius)
                return i;
        return -1;
    }

    private double TimeToX(TimeSpan time) =>
        Bounds.Width * (time.TotalSeconds / Duration.TotalSeconds);

    private TimeSpan XToTime(double x) =>
        TimeSpan.FromSeconds(x / Bounds.Width * Duration.TotalSeconds);
}
