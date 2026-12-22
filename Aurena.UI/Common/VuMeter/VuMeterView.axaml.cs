// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    /// <summary>
    ///     Target width in DIPs of one bar-plus-gap slot, deriving the bar count from the meter's width so a
    ///     wider window gets more bars rather than wider ones. Ignored when <see cref="BarCount" /> is set.
    /// </summary>
    public static readonly StyledProperty<double> BarPitchProperty =
        AvaloniaProperty.Register<VuMeterView, double>(nameof(BarPitch));

    /// <summary>
    ///     How present this meter is when live (the transport's sits far back behind the controls). Applied
    ///     as the bars' own opacity rather than as a second opacity on this wrapper, so only one opacity is
    ///     composited per frame.
    /// </summary>
    public static readonly StyledProperty<double> DimOpacityProperty =
        AvaloniaProperty.Register<VuMeterView, double>(nameof(DimOpacity), 1.0);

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
}