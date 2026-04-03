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
///     Custom control that renders a timeline bar with draggable split-point markers.
///     Phase 1: solid coloured rectangle background.
///     Future phase: swap background rendering to a Skia waveform — everything else unchanged.
/// </summary>
public class TrackTimelineControl : Control
{
    private const double MarkerWidth = 2.0;
    private const double HandleHeight = 12.0;
    private const double HandleWidth = 10.0;

    public static readonly StyledProperty<TimeSpan> DurationProperty =
        AvaloniaProperty.Register<TrackTimelineControl, TimeSpan>(nameof(Duration));

    public static readonly StyledProperty<ObservableCollection<TimeSpan>> SplitPointsProperty =
        AvaloniaProperty.Register<TrackTimelineControl, ObservableCollection<TimeSpan>>(
            nameof(SplitPoints), []);

    private static readonly IBrush TimelineBrush = new SolidColorBrush(Color.FromRgb(60, 60, 80));
    private static readonly IBrush MarkerBrush = new SolidColorBrush(Color.FromRgb(74, 158, 255));
    private static readonly IBrush HandleBrush = new SolidColorBrush(Color.FromRgb(74, 158, 255));

    private int _draggingIndex = -1;
    private double _dragStartX;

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
        else if (change.Property == DurationProperty)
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

        // Background — solid timeline bar (swap to waveform render here in phase 2)
        context.FillRectangle(TimelineBrush, bounds);

        if (Duration <= TimeSpan.Zero)
        {
            return;
        }

        // Split-point markers
        foreach (var point in SplitPoints)
        {
            var x = TimeToX(point);

            // Vertical line
            context.FillRectangle(
                MarkerBrush,
                new Rect(x - MarkerWidth / 2, 0, MarkerWidth, Bounds.Height));

            // Drag handle at top
            context.FillRectangle(
                HandleBrush,
                new Rect(x - HandleWidth / 2, 0, HandleWidth, HandleHeight));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (Duration <= TimeSpan.Zero || SplitPoints.Count == 0)
        {
            return;
        }

        var pos = e.GetPosition(this);
        _draggingIndex = FindMarkerAt(pos.X);

        if (_draggingIndex >= 0)
        {
            _dragStartX = pos.X;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_draggingIndex < 0 || Duration <= TimeSpan.Zero)
        {
            return;
        }

        var x = e.GetPosition(this).X;
        var newTime = XToTime(Math.Clamp(x, 0, Bounds.Width));

        SplitPoints[_draggingIndex] = newTime;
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

    private int FindMarkerAt(double x)
    {
        const double hitRadius = 8.0;

        for (var i = 0; i < SplitPoints.Count; i++)
        {
            var markerX = TimeToX(SplitPoints[i]);
            if (Math.Abs(x - markerX) <= hitRadius)
            {
                return i;
            }
        }

        return -1;
    }

    private double TimeToX(TimeSpan time)
    {
        return Bounds.Width * (time.TotalSeconds / Duration.TotalSeconds);
    }

    private TimeSpan XToTime(double x)
    {
        return TimeSpan.FromSeconds(x / Bounds.Width * Duration.TotalSeconds);
    }
}