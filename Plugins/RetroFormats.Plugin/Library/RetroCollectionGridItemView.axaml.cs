// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Library;

internal partial class RetroCollectionGridItemView : ReactiveUserControl<RetroCollectionViewModel>
{
    public static readonly StyledProperty<double> CalculatedHeightProperty =
        AvaloniaProperty.Register<RetroCollectionGridItemView, double>(nameof(CalculatedHeight), 100);

    public RetroCollectionGridItemView()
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
        PrecomputeHeight();
        base.OnAttachedToVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateHeight(e.NewSize.Width);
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