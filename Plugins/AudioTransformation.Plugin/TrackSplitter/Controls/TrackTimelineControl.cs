// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;

namespace AudioTransformation.Plugin.TrackSplitter.Controls;

/// <summary>
///     Custom control that renders an audio waveform with draggable split-point markers.
///     Supports mouse-wheel zoom (centred on cursor) and left-drag panning when zoomed in.
/// </summary>
public class TrackTimelineControl : Control
{
    private const double MarkerWidth = 2.0;
    private const double HandleHeight = 12.0;
    private const double HandleWidth = 10.0;
    private const double MaxZoom = 200.0;

    public static readonly StyledProperty<TimeSpan> DurationProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(Duration));

    public static readonly StyledProperty<ObservableCollection<TimeSpan>> SplitPointsProperty =
        AvaloniaProperty.Register<TrackTimelineControl, ObservableCollection<TimeSpan>>(
            nameof(SplitPoints), []);

    public static readonly StyledProperty<float[]> WaveformSamplesProperty =
        AvaloniaProperty.Register<TrackTimelineControl, float[]>(nameof(WaveformSamples), []);

    public static readonly StyledProperty<TimeSpan> ViewStartProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(ViewStart));

    public static readonly StyledProperty<TimeSpan> ViewEndProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(ViewEnd));

    public static readonly StyledProperty<int> SelectedSplitIndexProperty =
        AvaloniaProperty.Register<TrackTimelineControl, int>(nameof(SelectedSplitIndex), -1);

    public static readonly StyledProperty<TimeSpan> HighlightStartProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(HighlightStart));

    public static readonly StyledProperty<TimeSpan> HighlightEndProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(HighlightEnd));

    public static readonly StyledProperty<ICommand?> RegionSelectedCommandProperty =
        AvaloniaProperty.Register<TrackTimelineControl, ICommand?>(nameof(RegionSelectedCommand));

    public static readonly StyledProperty<ICommand?> SeekToPositionCommandProperty =
        AvaloniaProperty.Register<TrackTimelineControl, ICommand?>(nameof(SeekToPositionCommand));

    public static readonly StyledProperty<TimeSpan?> PlaybackPositionProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan?>(nameof(PlaybackPosition));

    // SelectedHandleBrush is always white — needs contrast against both the accent and the background
    private static readonly IBrush SelectedHandleBrush = new SolidColorBrush(Colors.White);

    // Accent-derived brushes — rebuilt whenever the accent brush's color changes
    private SolidColorBrush? _accentBrushRef; // the live resource brush we're subscribed to
    private IBrush _backgroundBrush = new SolidColorBrush(Color.FromRgb(30, 30, 38));
    private Color _cachedAccentColor;

    // ─── Interaction state ────────────────────────────────────────────────────
    private int _draggingIndex = -1;
    private float[]? _geometrySamples;
    private double _geometryViewOffset;
    private double _geometryWidth;
    private double _geometryZoom;
    private IBrush _handleBrush = new SolidColorBrush(Color.FromRgb(74, 158, 255));
    private IBrush _highlightBrush = new SolidColorBrush(Color.FromArgb(55, 100, 160, 220));
    private bool _isPanning;
    private IBrush _markerLineBrush = new SolidColorBrush(Color.FromRgb(130, 130, 138)); // neutral gray
    private double _panStartOffset;
    private double _panStartX;
    private double _viewOffset;
    private IBrush _waveformBrush = new SolidColorBrush(Color.FromArgb(180, 100, 160, 220));

    // ─── Geometry cache ───────────────────────────────────────────────────────
    private StreamGeometry? _waveformGeometry;

    // ─── View state ───────────────────────────────────────────────────────────
    // _zoom: 1.0 = full file visible; 2.0 = half the file visible; etc.
    // _viewOffset: normalised left-edge position (0..1 - 1/_zoom).
    private double _zoom = 1.0;

    public TrackTimelineControl()
    {
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) =>
        {
            // Force EnsureBrushes to re-subscribe (resource may come from a different
            // theme dictionary) and rebuild all theme-dependent brushes
            if (_accentBrushRef is not null)
            {
                _accentBrushRef.PropertyChanged -= OnAccentBrushPropertyChanged;
            }

            _accentBrushRef = null;
            _cachedAccentColor = default;
            InvalidateVisual();
        };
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

    public TimeSpan ViewStart
    {
        get => GetValue(ViewStartProperty);
        private set => SetValue(ViewStartProperty, value);
    }

    public TimeSpan ViewEnd
    {
        get => GetValue(ViewEndProperty);
        private set => SetValue(ViewEndProperty, value);
    }

    public int SelectedSplitIndex
    {
        get => GetValue(SelectedSplitIndexProperty);
        set => SetValue(SelectedSplitIndexProperty, value);
    }

    public TimeSpan HighlightStart
    {
        get => GetValue(HighlightStartProperty);
        set => SetValue(HighlightStartProperty, value);
    }

    public TimeSpan HighlightEnd
    {
        get => GetValue(HighlightEndProperty);
        set => SetValue(HighlightEndProperty, value);
    }

    public ICommand? RegionSelectedCommand
    {
        get => GetValue(RegionSelectedCommandProperty);
        set => SetValue(RegionSelectedCommandProperty, value);
    }

    public ICommand? SeekToPositionCommand
    {
        get => GetValue(SeekToPositionCommandProperty);
        set => SetValue(SeekToPositionCommandProperty, value);
    }

    public TimeSpan? PlaybackPosition
    {
        get => GetValue(PlaybackPositionProperty);
        set => SetValue(PlaybackPositionProperty, value);
    }

    // ─── Property change ─────────────────────────────────────────────────────

    private void EnsureBrushes()
    {
        // Track the live resource brush so we can subscribe to in-place color mutations
        // (AccentColourService mutates SolidColorBrush.Color rather than replacing the resource)
        var resourceBrush = ResolveAccentBrush();
        if (!ReferenceEquals(resourceBrush, _accentBrushRef))
        {
            if (_accentBrushRef is not null)
            {
                _accentBrushRef.PropertyChanged -= OnAccentBrushPropertyChanged;
            }

            _accentBrushRef = resourceBrush;
            if (_accentBrushRef is not null)
            {
                _accentBrushRef.PropertyChanged += OnAccentBrushPropertyChanged;
            }

            _cachedAccentColor = default; // force rebuild
        }

        var accent = resourceBrush?.Color ?? Color.FromRgb(74, 158, 255);
        if (accent == _cachedAccentColor)
        {
            return;
        }

        _cachedAccentColor = accent;

        var isDark = ActualThemeVariant != ThemeVariant.Light;
        _backgroundBrush = new SolidColorBrush(isDark
            ? Color.FromRgb(30, 30, 38)
            : Color.FromRgb(218, 218, 226));
        _markerLineBrush = new SolidColorBrush(isDark
            ? Color.FromRgb(160, 160, 168) // light grey visible on dark bg
            : Color.FromRgb(100, 100, 108)); // darker grey visible on light bg
        _waveformBrush = new SolidColorBrush(Color.FromArgb(180, accent.R, accent.G, accent.B));
        _handleBrush = new SolidColorBrush(accent);
        _highlightBrush = new SolidColorBrush(Color.FromArgb(55, accent.R, accent.G, accent.B));
    }

    private void OnAccentBrushPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == SolidColorBrush.ColorProperty)
        {
            _cachedAccentColor = default;
            InvalidateVisual();
        }
    }

    private SolidColorBrush? ResolveAccentBrush()
    {
        if (this.TryFindResource("SemiColorPrimary", ActualThemeVariant, out var val))
        {
            return val as SolidColorBrush;
        }

        return null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SplitPointsProperty)
        {
            if (change.OldValue is ObservableCollection<TimeSpan> old)
            {
                old.CollectionChanged -= OnSplitPointsChanged;
            }

            if (change.NewValue is ObservableCollection<TimeSpan> updated)
            {
                updated.CollectionChanged += OnSplitPointsChanged;
            }

            InvalidateVisual();
        }
        else if (change.Property == WaveformSamplesProperty)
        {
            _waveformGeometry = null;
            _geometrySamples = null;
            InvalidateVisual();
        }
        else if (change.Property == DurationProperty || change.Property == BoundsProperty)
        {
            UpdateViewRange();
            InvalidateVisual();
        }
        else if (change.Property == SelectedSplitIndexProperty ||
                 change.Property == HighlightStartProperty ||
                 change.Property == HighlightEndProperty ||
                 change.Property == PlaybackPositionProperty)
        {
            InvalidateVisual();
        }
    }

    private void OnSplitPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateVisual();
    }

    // ─── Render ──────────────────────────────────────────────────────────────

    public override void Render(DrawingContext context)
    {
        EnsureBrushes();

        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        context.FillRectangle(_backgroundBrush, bounds);

        var samples = WaveformSamples;
        if (samples.Length > 0 && bounds.Width > 0 && bounds.Height > 0)
        {
            var geo = GetOrBuildGeometry(samples, bounds.Width, bounds.Height);
            context.DrawGeometry(_waveformBrush, null, geo);
        }

        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        // Highlight the selected track region
        var hlStart = HighlightStart;
        var hlEnd = HighlightEnd;
        if (hlEnd > hlStart)
        {
            var x1 = Math.Max(TimeToX(hlStart), 0);
            var x2 = Math.Min(TimeToX(hlEnd), bounds.Width);
            if (x2 > x1)
            {
                context.FillRectangle(_highlightBrush, new Rect(x1, 0, x2 - x1, bounds.Height));
            }
        }

        var selectedIdx = SelectedSplitIndex;
        for (var i = 0; i < SplitPoints.Count; i++)
        {
            var x = TimeToX(SplitPoints[i]);
            if (x < -HandleWidth / 2 || x > bounds.Width + HandleWidth / 2)
            {
                continue;
            }

            context.FillRectangle(_markerLineBrush,
                new Rect(x - MarkerWidth / 2, 0, MarkerWidth, bounds.Height));
            context.FillRectangle(i == selectedIdx ? SelectedHandleBrush : _handleBrush,
                new Rect(x - HandleWidth / 2, 0, HandleWidth, HandleHeight));
        }

        // Playback position line — drawn on top of everything else
        var playPos = PlaybackPosition;
        if (playPos.HasValue)
        {
            var px = TimeToX(playPos.Value);
            if (px >= 0 && px <= bounds.Width)
            {
                context.FillRectangle(Brushes.White,
                    new Rect(px - 0.75, 0, 1.5, bounds.Height));
            }
        }
    }

    // ─── Geometry builder ────────────────────────────────────────────────────

    private StreamGeometry GetOrBuildGeometry(float[] samples, double width, double height)
    {
        if (_waveformGeometry is not null &&
            ReferenceEquals(_geometrySamples, samples) &&
            Math.Abs(_geometryWidth - width) < 0.5 &&
            Math.Abs(_geometryZoom - _zoom) < 0.0001 &&
            Math.Abs(_geometryViewOffset - _viewOffset) < 0.0001)
        {
            return _waveformGeometry;
        }

        var geo = new StreamGeometry();
        var centerY = height / 2.0;
        var halfH = centerY * 0.9;
        var pixelW = (int)Math.Ceiling(width);

        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, centerY));

            for (var px = 0; px < pixelW; px++)
            {
                var peak = SamplePeakForPixel(samples, px, pixelW, _viewOffset, _zoom);
                ctx.LineTo(new Point(px, centerY - peak * halfH));
            }

            ctx.LineTo(new Point(pixelW - 1, centerY));

            for (var px = pixelW - 1; px >= 0; px--)
            {
                var peak = SamplePeakForPixel(samples, px, pixelW, _viewOffset, _zoom);
                ctx.LineTo(new Point(px, centerY + peak * halfH));
            }

            ctx.EndFigure(true);
        }

        _waveformGeometry = geo;
        _geometrySamples = samples;
        _geometryWidth = width;
        _geometryZoom = _zoom;
        _geometryViewOffset = _viewOffset;
        return geo;
    }

    private static float SamplePeakForPixel(float[] samples, int px, int pixelW,
        double viewOffset, double zoom)
    {
        var normStart = viewOffset + px / (pixelW * zoom);
        var normEnd = viewOffset + (px + 1) / (pixelW * zoom);
        var startSampleF = normStart * samples.Length;
        var endSampleF = normEnd * samples.Length;

        if (endSampleF - startSampleF >= 1.0)
        {
            // Multiple samples per pixel — take the max (best representation of energy)
            var start = Math.Clamp((int)startSampleF, 0, samples.Length - 1);
            var end = Math.Clamp((int)Math.Ceiling(endSampleF), start + 1, samples.Length);
            var peak = 0f;
            for (var i = start; i < end; i++)
            {
                if (samples[i] > peak)
                {
                    peak = samples[i];
                }
            }

            return peak;
        }

        // Sub-sample resolution — Catmull-Rom interpolation for a smooth curve
        var centerPos = (startSampleF + endSampleF) * 0.5;
        return CatmullRom(samples, centerPos);
    }

    /// <summary>Catmull-Rom spline sample — smooth, passes through data points.</summary>
    private static float CatmullRom(float[] samples, double pos)
    {
        var i1 = (int)pos;
        var t = (float)(pos - i1);

        var p0 = i1 > 0 ? samples[i1 - 1] : samples[0];
        var p1 = samples[i1];
        var p2 = i1 + 1 < samples.Length ? samples[i1 + 1] : p1;
        var p3 = i1 + 2 < samples.Length ? samples[i1 + 2] : p2;

        var result = 0.5f * (2f * p1
                             + (-p0 + p2) * t
                             + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                             + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);

        return Math.Clamp(result, 0f, 1f);
    }

    // ─── Mouse wheel zoom ────────────────────────────────────────────────────

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Duration <= TimeSpan.Zero || Bounds.Width <= 0)
        {
            return;
        }

        var cursorX = e.GetPosition(this).X;

        // Normalised timeline position under the cursor
        var cursorNorm = _viewOffset + cursorX / (Bounds.Width * _zoom);

        // Apply zoom factor
        var factor = e.Delta.Y > 0 ? 1.25 : 1.0 / 1.25;
        _zoom = Math.Clamp(_zoom * factor, 1.0, MaxZoom);

        // Reset offset if fully zoomed out
        if (_zoom <= 1.0)
        {
            _zoom = 1.0;
            _viewOffset = 0.0;
        }
        else
        {
            // Keep the time under the cursor at the same screen X
            _viewOffset = cursorNorm - cursorX / (Bounds.Width * _zoom);
            ClampViewOffset();
        }

        _waveformGeometry = null;
        UpdateViewRange();
        InvalidateVisual();
        e.Handled = true;
    }

    // ─── Pointer interaction ─────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        var pos = e.GetPosition(this);
        var prop = e.GetCurrentPoint(this).Properties;

        if (prop.IsLeftButtonPressed)
        {
            _draggingIndex = FindMarkerAt(pos.X);

            if (_draggingIndex >= 0)
            {
                SelectedSplitIndex = _draggingIndex;
                e.Pointer.Capture(this);
                e.Handled = true;
            }
            else
            {
                var clickedTime = XToTime(pos.X);

                // Select the track region at the clicked position
                RegionSelectedCommand?.Execute(clickedTime);

                // Seek preview playback to the clicked position
                SeekToPositionCommand?.Execute(clickedTime);

                if (_zoom > 1.0)
                {
                    _isPanning = true;
                    _panStartX = pos.X;
                    _panStartOffset = _viewOffset;
                    e.Pointer.Capture(this);
                    e.Handled = true;
                }
            }
        }
        else if (prop.IsRightButtonPressed)
        {
            var index = FindMarkerAt(pos.X);
            ShowContextMenu(index, pos.X);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_draggingIndex >= 0 && Duration > TimeSpan.Zero)
        {
            var x = e.GetPosition(this).X;
            SplitPoints[_draggingIndex] = XToTime(Math.Clamp(x, 0, Bounds.Width));
            InvalidateVisual();
            e.Handled = true;
        }
        else if (_isPanning)
        {
            var x = e.GetPosition(this).X;
            var delta = (x - _panStartX) / (Bounds.Width * _zoom);
            _viewOffset = Math.Clamp(_panStartOffset - delta, 0,
                Math.Max(0, 1.0 - 1.0 / _zoom));
            _waveformGeometry = null;
            UpdateViewRange();
            InvalidateVisual();
            e.Handled = true;
        }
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
        else if (_isPanning)
        {
            _isPanning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private void ShowContextMenu(int markerIndex, double pointerX)
    {
        var menu = new ContextMenu();

        if (markerIndex >= 0)
        {
            var deleteItem = new MenuItem { Header = "Delete split" };
            deleteItem.Click += (_, _) =>
            {
                if (markerIndex < SplitPoints.Count)
                {
                    SplitPoints.RemoveAt(markerIndex);
                }
            };
            menu.Items.Add(deleteItem);
        }
        else
        {
            var time = XToTime(pointerX);
            var addItem = new MenuItem { Header = "Add split" };
            addItem.Click += (_, _) => SplitPoints.Add(time);
            menu.Items.Add(addItem);
        }

        menu.Open(this);
    }

    private void UpdateViewRange()
    {
        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        var totalSecs = Duration.TotalSeconds;
        ViewStart = TimeSpan.FromSeconds(_viewOffset * totalSecs);
        ViewEnd = TimeSpan.FromSeconds((_viewOffset + 1.0 / _zoom) * totalSecs);
    }

    private void ClampViewOffset()
    {
        var maxOffset = Math.Max(0, 1.0 - 1.0 / _zoom);
        _viewOffset = Math.Clamp(_viewOffset, 0, maxOffset);
    }

    private int FindMarkerAt(double x)
    {
        const double hitRadius = 8.0;
        for (var i = 0; i < SplitPoints.Count; i++)
        {
            var markerX = TimeToX(SplitPoints[i]);
            if (markerX >= -hitRadius && markerX <= Bounds.Width + hitRadius &&
                Math.Abs(x - markerX) <= hitRadius)
            {
                return i;
            }
        }

        return -1;
    }

    private double TimeToX(TimeSpan time)
    {
        var norm = time.TotalSeconds / Duration.TotalSeconds;
        return (norm - _viewOffset) * _zoom * Bounds.Width;
    }

    private TimeSpan XToTime(double x)
    {
        var norm = _viewOffset + x / (Bounds.Width * _zoom);
        return TimeSpan.FromSeconds(Math.Clamp(norm, 0, 1) * Duration.TotalSeconds);
    }
}