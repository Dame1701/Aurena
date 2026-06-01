// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Albums;

public partial class AlbumGridItemView : ReactiveUserControl<AlbumGridItemViewModel>
{
    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<AlbumGridItemView, double>(nameof(CalculatedHeight), 100);

    private IDisposable? _repeaterBoundsSubscription;

    public AlbumGridItemView()
    {
        InitializeComponent();
    }

    public double CalculatedHeight
    {
        get => GetValue(CalculatedHeightProperty);
        set => SetValue(CalculatedHeightProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (Parent is ItemsRepeater repeater)
        {
            _repeaterBoundsSubscription = repeater
                .GetObservable(Visual.BoundsProperty)
                .Subscribe(_ => PrecomputeHeight());
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _repeaterBoundsSubscription?.Dispose();
        _repeaterBoundsSubscription = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void PrecomputeHeight()
    {
        if (Parent is not ItemsRepeater repeater || repeater.Bounds.Width <= 0)
        {
            return;
        }

        if (repeater.Layout is not UniformGridLayout uniformGrid)
        {
            return;
        }

        var columnCount = Math.Max(1, (int)(repeater.Bounds.Width / uniformGrid.MinItemWidth));
        var slotWidth = repeater.Bounds.Width / columnCount;
        UpdateHeight(slotWidth - Margin.Left - Margin.Right);
    }

    private void UpdateHeight(double width)
    {
        if (width <= 0)
        {
            return;
        }

        CalculatedHeight = width;
    }
}