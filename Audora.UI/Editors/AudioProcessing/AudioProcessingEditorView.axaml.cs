// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.ReactiveUI;

namespace Audora.UI.Editors;

public partial class AudioProcessingEditorView : ReactiveUserControl<AudioProcessingEditorViewModel>
{
    public AudioProcessingEditorView()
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