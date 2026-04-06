// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia.Interactivity;
using Avalonia.ReactiveUI;

namespace Audora.UI.Editors;

public partial class ThemesEditorView : ReactiveUserControl<ThemesEditorViewModel>
{
    public ThemesEditorView()
    {
        InitializeComponent();
        AccentSwatchButton.Click += OnAccentSwatchButtonClick;
    }

    private async void OnAccentSwatchButtonClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ThemesEditorViewModel vm)
        {
            return;
        }

        var original = vm.CustomAccentColor;

        var result = await MessageDialog.ShowColourPickerAsync(
            this,
            original,
            color => vm.CustomAccentColor = color); // live preview

        // Revert to original if cancelled
        vm.CustomAccentColor = result ?? original;
    }
}