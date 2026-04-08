// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.ReactiveUI;

namespace Audora.UI.Common;

public partial class VuMeterView : ReactiveUserControl<VuMeterViewModel>
{
    public static readonly StyledProperty<bool> ShowLabelsProperty =
        AvaloniaProperty.Register<VuMeterView, bool>(nameof(ShowLabels), defaultValue: true);

    public static readonly StyledProperty<bool> ShowBarBackgroundProperty =
        AvaloniaProperty.Register<VuMeterView, bool>(nameof(ShowBarBackground), defaultValue: true);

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
}
