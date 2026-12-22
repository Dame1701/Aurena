// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
            && sender is Slider { DataContext: EqualiserBand band })
        {
            band.Gain = 0;
            e.Handled = true;
        }
    }
}