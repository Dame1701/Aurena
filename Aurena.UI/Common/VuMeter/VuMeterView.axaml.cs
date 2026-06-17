// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Common;

internal partial class VuMeterView : ReactiveUserControl<VuMeterViewModel>
{
    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<VuMeterView, bool>(nameof(ShowLabels), true);

    public static readonly StyledProperty<bool> ShowBarBackgroundProperty =
        AvaloniaProperty.Register<VuMeterView, bool>(nameof(ShowBarBackground), true);

    public static readonly StyledProperty<int> BarCountProperty =
        AvaloniaProperty.Register<VuMeterView, int>(nameof(BarCount));

    public static readonly StyledProperty<double> BarWidthRatioProperty =
        AvaloniaProperty.Register<VuMeterView, double>(nameof(BarWidthRatio), 1.0);

    public VuMeterView()
    {
        InitializeComponent();
    }

    public bool ShowLabels
    {
        get => GetValue(ShowLabelsProperty);
        set => SetValue(ShowLabelsProperty, value);
    }

    public bool ShowBarBackground
    {
        get => GetValue(ShowBarBackgroundProperty);
        set => SetValue(ShowBarBackgroundProperty, value);
    }

    public int BarCount
    {
        get => GetValue(BarCountProperty);
        set => SetValue(BarCountProperty, value);
    }

    public double BarWidthRatio
    {
        get => GetValue(BarWidthRatioProperty);
        set => SetValue(BarWidthRatioProperty, value);
    }
}