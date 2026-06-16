// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Editors;

internal partial class EqualiserSettingsView : ReactiveUserControl<AudioProcessingEditorViewModel>
{
    public EqualiserSettingsView()
    {
        InitializeComponent();
    }

    private void OnBandSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(null).Properties.IsRightButtonPressed
            && sender is Slider { DataContext: EqualizerBand band })
        {
            band.Gain = 0;
            e.Handled = true;
        }
    }
}